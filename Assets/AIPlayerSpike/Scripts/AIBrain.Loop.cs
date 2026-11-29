// AIBrain's decision loop (refactor S5, moved unchanged from AIDecisions.cs): per tick, motion boundaries,
// self-defence, request and response, candidates (BuildCandidates; the generator is AIBrain.Candidates.cs) and input,
// settings. The preparation path is in AIBrain.Prep.cs.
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
    // ------------------------------------------------------------------ per-tick

    public const float ExecutionReviewSeconds = 2f;   // 2026-11-08 user decision: 5 -> 2 s (the decision model is cheap now)
    public static string ExecutionObservation => string.IsNullOrEmpty(S.ExecutionReason) ? "없음" :
        // 반복오류 F: the head names the goal that holds now (a run kept from an earlier goal is said as that, AIExecLabel)
        AIExecLabel.Head(S.ExecutionGoalRevision, S.ExecutionGoalText, S.ExecutionRun, AIGoals.GoalRevision, AIGoals.Goal.Text) + " " + S.ExecutionReason;

    public static void ObserveExecution(string reason)
        => ObserveExecution(reason, null);

    public static void ObserveExecution(string reason, AISkill source)
    {
        source?.BindObservationGoal();
        S.ExecutionRevision++;
        S.ExecutionReason = reason;
        S.ExecutionGoalRevision = source?.ObservationGoalRevision ?? AIGoals.GoalRevision;
        S.ExecutionGoalText = source?.ObservationGoalText ?? AIGoals.Goal.Text;
        S.ExecutionRun = source?.Run ?? 0;
        _needCall = true;
        _needReason = ExecutionObservation;
        AIPlanner.AddExecutionObservation(ExecutionObservation);
    }

    public static void OnGoalObservationChanged()
    {
        S.ExecutionReason = "";
        S.ExecutionGoalText = "";
        S.ExecutionGoalRevision = AIGoals.GoalRevision;
        S.ExecutionRun = 0;
        S.AskedExecutionRevision = ++S.ExecutionRevision;
    }

    // 2026-11-08 user decision: a rejected completion no longer holds the next call for ExecutionReviewSeconds; the
    // ordinary peaceful floor from the last call start applies. (ExecutionReviewSeconds still paces the re-issue of an
    // unchanged pending observation in AISkill.)
    public static void ObserveIncompleteCompletion(string reason, float now)
    {
        ObserveExecution(reason);
    }

    private static void RefreshPendingExecution(float now)
    {
        // Fresh events still call ObserveExecution immediately. Repeating an unchanged
        // pending condition waits until its previous decision has been consumed.
        if (_req != null || S.Preparation != null || _needCall ||
            S.ExecutionRevision != S.AskedExecutionRevision) return;
        AIBody.Current?.RefreshPendingObservation(now);
    }

    public static void Tick(World server, Entity player, float now)
    {
        var em = server.EntityManager;
        if (!em.Exists(player)) { CancelPendingChoices("player entity gone"); return; }
        // TEST ONLY: /ai hold (no decisions, self-defence, reflex, goal checks or reports) and a /ai tp on its way
        if (AITestControl.BlocksBrain(server, player, now)) return;
        // 폭발 벽 터뜨리기 1차 (2-3): no decision, gather script or prefetch while the body backs off from a lit wall
        if (AIDetonate.Locked) return;
        // 결함 4 (2026-11-16): the first frame the brain runs after a block (the two above note themselves: BlocksBrain and the
        // lock's start; down below) — before any reading of the combat mode — closes the fight whose 3 s quiet the block hid;
        // the next threat opens a new one, classified again
        if (S._blockSince >= 0f) CombatAfterBlock(server, player, now);
        AIExpedition.Observe(server, player);
        AIExpedition.EnforceExplicitLimit(server, player, now);
        AITestSwitches.Refresh(now);
        AISceneLog.Refresh(now);   // scene replay S0: recording switches and the background writer's messages
        // scene replay S0 final review F2: a slice of the recording's warm-up while this agent's next capture is a whole
        // one (nothing otherwise, and nothing while recording is off; it does not touch what the brain decides)
        try { using (AIFrameProf.S("scene.warm")) AIWState.Warm(AIAgent.Cur, server, player); } catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: warm-up failed", e); }
        try { AIChargeWatch.Frame(server); } catch (Exception e) { AIPlayerSpikeMod.LogError("charge watch failed", e); }   // once per frame (combat stage 2)
        try { using (AIFrameProf.S("baseprobe")) AIBaseProbe.Frame(server, player, now); } catch (Exception e) { AIPlayerSpikeMod.LogError("base probe failed", e); }
        try { using (AIFrameProf.S("edge.frame")) AIEdge.Frame(server, player); } catch (Exception e) { AIPlayerSpikeMod.LogError("edge frame failed", e); }   // 단계 2 G9: finished options   // test only, off unless /ai baseprobe (코어-안전지대 단계 1)
        try { using (AIFrameProf.S("motion")) AIMotion.Frame(server, player, AIBody.Current, now); } catch (Exception e) { AIPlayerSpikeMod.LogError("motion: frame failed", e); }
        // remembered-frontier search running as a background job: a few hundred tiles per frame (~3-5 ms)
        if (S._fJob != null)
        {
            try
            {
                S._fJobFrames++;
                bool fDone; using (AIFrameProf.S("frontier.job")) fDone = S._fJob.Step(FrontierTilesPerFrame);
                if (fDone)
                {
                    FrontierJobDone(S, now, $"in the background over {S._fJobFrames} frames");
                    if (S._fPending)
                    {
                        S._fPending = false;
                        if (Goal.kind != GoalKind.None)
                        {
                            _needCall = true; _needReason = "탐색 끝 찾기 끝남(기억한 탐색 끝 후보가 생김)";
                            // the 2 s placeholder wait ("only 'wait' is possible") would hold this call back by the
                            // running-skill gap until it ends (a new explore goal stood 2.0 s, ai2 polish 2): stop it
                            // The selected wait continues until the model changes it.
                        }
                    }
                }
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("brain: frontier job failed", e); S._fJob = null; S._fPending = false; }
        }
        if (Goal.kind == GoalKind.None)
        {
            // HEAD decision 2026-11-04: with no goal, defend itself (self-defence episode) instead of standing still
            // while being hit. 재검수 R1 (2026-11-08): the watches below also run with no goal (new enemy, health drop,
            // back up, base edge); the idle gate (AIRunGate.IdleHold) lets only the issue triggers call.
            SelfDefence(server, player, now);
        }

        // Down (health 0, respawning at the core): no skill can act, so no calls until the AI is back up.
        int hpNow = em.HasComponent<HealthCD>(player) ? em.GetComponentData<HealthCD>(player).health : 1;
        // 가방상자 실기4 결함 8 (t143.6 'AI is down (health 0)' → t143.7 'back up (health 102)' at the connect: the stand-up line
        // stayed in the recent results for 73 decisions): a health of 0 read before this body was ever read alive is the
        // connect's unset health, no down — nothing is decided on it and no down / stand-up is recorded
        if (hpNow > 0) _aliveBody = player;
        else if (!AIDownWatch.Down(hpNow, _aliveBody == player)) return;
        if (hpNow <= 0)
        {
            if (!_wasDown)
            {
                _wasDown = true;
                AIPlayerSpikeMod.Log("BRAIN: AI is down (health 0); no decision calls until it is back up");
                AbortRequest("AI down");
                CombatTrack(now, false, "쓰러짐");
                BrainBlocked("down", now);   // 결함 4: no reading of the combat mode until the stand-up (CombatAfterBlock there)
                if (Verbose) AIPlayerSpikeMod.Reply("AI: 쓰러졌습니다. 다시 일어날 때까지 판단을 쉽니다.", ChatKind.Status);
            }
            return;
        }
        if (_wasDown)
        {
            _wasDown = false;
            _seenEnemies.Clear();
            _hpAtLastCall = -1;
            _needCall = true;
            _needReason = "쓰러졌다가 코어에서 다시 일어남"; MarkIssue("쓰러졌다가");
            // 선택지 사실 결함 ⑤ (2026-11-10, melee #428): a down with no skill running left no line in the recent results, so
            // '파들어가기 완료: 도착' read as just before the same dig again; the down and the stand-up are said here
            var upAt = AIBody.TileOf(AIBody.Pos(server, player));
            bool skillSaid = _recent.Last != null && _recent.Last.Contains("AI가 쓰러짐");   // 검수 1 S12: only the skill's own down line, not an earlier stand-up line
            _recent.Add("쓰러짐", (skillSaid ? "" : "쓰러짐(체력 0, 그때 하던 기술 없음) → ") + $"코어에서 다시 일어남(지금 {upAt.x},{upAt.y})");
            AIPlayerSpikeMod.Log($"BRAIN: AI is back up (health {hpNow}); deciding again");
        }

        // motion boundaries: a held switch starts at the next boundary; an emergency asks again at once
        if (_inCombat && now - _lastEmergencyCheck >= 0.1f)
        {
            _lastEmergencyCheck = now;
            string emg = EmergencyNow(server, player, hpNow);
            if (emg != null)
            {
                // New facts trigger another decision while the selected switch remains valid.
                if (!_needCall || !EmergencyRule(_needReason, S._needEmergency)) { _needCall = true; _needReason = emg; S._needEmergency = true; MarkIssue("긴급"); }
            }
        }
        ChargeTrigger(server, player, now);
        // combat stage 2 (HEAD review item 4): the waiting switch and a newly arrived answer are settled in one place —
        // when an answer is ready this frame it goes first (it replaces, drops or leaves the waiting switch, AIRunGate)
        if (_held != null && !(_req != null && _req.isDone)) using (AIFrameProf.S("decision.held")) TryApplyHeld(server, player, now);

        // goal done (LLM follow 3 min, store/home/farm/cook, gather/craft count): AIGoals.CheckDone (refactor S3)
        bool goalDone; using (AIFrameProf.S("goals.check")) goalDone = AIGoals.CheckDone(server, player, now);
        if (goalDone) return;
        if (AIPlanner.TickPendingStop(server, player, now)) return;   // review 고칠 것-4: an upper LLM stop held through a fight
        if (AITestSwitches.CombatScript && CombatScriptTick(server, player, now)) return;   // 전투 스크립트 1a (AIBrain.CombatScript.cs): on unless AIPlayers/combatscript.off exists (기본 켬); true = the script holds this fight
        // 기지 설계 ②단계 N9 (Q1 (가)) · review-D 꼭1: a move of the base design taken at the step boundary, or one going on — here, after the
        // self-defence, the down, the emergency, the goal end and the combat script (a fight or a down comes first: the move skill lets go
        // with its state kept and is taken up after). Not right after the detonation lock: the combat branch (combat-grave) puts its own
        // CombatAfterBlock line there — this line stays apart from it, and the brain's combat lines run before it as that branch expects
        if (AIBaseTidyRun.Owns(server, player, now)) return;
        if (AIBaseWidenRun.Owns(server, player, now)) return;   // 기지 넓히기 W2 (plan 2.1): the widen dig job taken at the step boundary, right after the move (same place, same rules: a fight or a down first)
        if (SalvTakeOwns(server, player, now)) return;   // 분해대 되찾기 자동 (2026-11-25, AIBrain.SalvTake.cs): an item left in the salvage station taken back at a step boundary (under any goal that does not salvage it; near and in view)

        // combat stage 2: the swing a "hit again" waited for is over -> start the next swing now, also while a request is
        // in flight (in combat one always is; S2 live run: placed after the request block, none of 17 queued swings started)
        if (S._nextHitNow)
        {
            S._nextHitNow = false;
            ApplyNextHit(server, player, now);
        }

        // 검수 S1: the moving run's sightings also update while a request is in flight.
        if (AIBody.Current is TravelSkill moving && moving.Moving && now - S._lastTravelWatch >= 0.5f)
        {
            S._lastTravelWatch = now;
            using (AIFrameProf.S("travelwatch")) TravelWatch(server, AIObservation.Take(server, player, true), now);
        }
        RefreshPendingExecution(now);
        if (S.ExecutionRevision != S.AskedExecutionRevision)
        {
            _needCall = true; _needReason = ExecutionObservation;
        }
        // 폭발 벽 2차 2-5 (F3): after a dodge (or its own blast zone) the brain waits out of combat — no script pick applied
        // (StepScriptApply reads AIDetonate.Waiting) and no new call below; self-defence, the down, the goal end and the
        // combat watch above and below still run
        bool blastWait = AIDetonate.BrainWait(_inCombat || CombatModeOn, _sd, hpNow <= 0);
        StepScriptApply(server, player, now);   // 실행 스크립트(채집·①, AIBrain.StepScript.cs): the pick of the build that just finished
        if (_req != null)
        {
            if (_req.isDone)
            {
                S._lastAnswerAt = now;   // 3-지연.md
                using (AIFrameProf.S("decision.answer")) HandleResponse(server, player, now);
            }
            else if (now - _reqStart > Settings().timeoutSeconds)
            {
                AIPlayerSpikeMod.Log($"DECISION #{_reqId} timeout after {now - _reqStart:F1}s");
                AbortRequest("timeout");
                CallFailed(server, player, now, "시간 초과", FailKind.Timeout);
            }
            else if (!_reflex && now - _reqStart > Settings().lateAfterSeconds)
            {
                // a prefetch is asked while the skill still runs: the reflex is only for a decision that is late
                // while nothing (valid) runs
                if (!(_reqPrefetch && !_prefetchSkillDone)) SetReflex(true, $"no response after {now - _reqStart:F1}s");
            }
            return;
        }

        if (_applyQueuedNow)
        {
            _applyQueuedNow = false;
            ApplyQueued(server, player, now);
            if (AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running) return;
        }

        bool running = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running;
        // 채집 스크립트: nothing is asked ahead (a pick takes no round trip), and a running action is looked at again every
        // GatherScriptHeartbeatSeconds (with no model there is no other clock that notices an action going nowhere)
        // 이동탐험 커밋 1: the heartbeat and "an area decides now" are asked of the area table (AIBrain.StepScript.cs) — the same
        // values as the lines that named the gather script and the ① rules here before (gsNow, csNow). ssBeat is read before
        // the frame hook as gsNow was. ssNow is read after it as csNow was; its gather part was read before it, and the frame
        // hooks do not change that part (they close lists only at a ① step, never at a gather step)
        var ssBeat = StepScriptHeartbeat();
        StepScriptFrame(server, player, now, running);   // 실행 스크립트: every frame (the gather script: its seconds standing, a fight's place)
        if (ssBeat != null && running && !_needCall && S.Preparation == null && now - _lastCallStart >= ssBeat.HeartbeatSeconds) { _needCall = true; _needReason = ssBeat.HeartbeatWhy; }
        // 실행층 정비 ① (design 6장: the ① rules' own heartbeat is in CraftScriptFrame): no prefetch is asked and no call cost checked while they decide
        bool ssNow = StepScriptInCharge();   // 실기 6 K9: the idle work decides too (a wait it picked is not prefetched to the model)

        // prefetch: the running skill is about to end by itself -> ask now what to do after it
        if (!ssNow && S.Preparation == null && running && !AIInventoryMenu.Active && !_needCall && _queued == null && _prefetchFor != AIBody.Current && now >= _retryAt && now - _lastEtaCheck >= 0.1f)
        {
            _lastEtaCheck = now;
            float eta = -1f;
            try { eta = AIBody.Current.EtaSeconds(server, player); } catch (Exception e) { AIPlayerSpikeMod.LogError("brain: eta failed", e); }
            if (eta >= 0f && eta <= PrefetchLeadSeconds && now - _lastCallStart >= Settings().idleGapSeconds && CallBudgetOk(now))
            {
                _prefetchFor = AIBody.Current;
                Send(server, player, now, $"곧 끝남: 지금 하는 '{AIBody.Current.Name}'({AIBody.Current.Key})이 약 {eta:F1}초 뒤 끝남. 끝난 뒤 이어서 할 행동을 고른다", true);
                return;
            }
        }
        if (!running && !_needCall) { _needCall = true; _needReason = "할 일 없음"; }

        // premise watch while a skill runs
        if (running && now - _lastWatch >= 0.5f)
        {
            _lastWatch = now;
            var gathering = AIBody.Current as AIGatherSkill;
            var o = AIObservation.Take(server, player, gathering != null);
            gathering?.ObserveDiscoveries(o);
            // 단계 3: enemies that cannot come do not make a fight; 전투 선택지정비: the reading goes through the combat mode (3 s end)
            _inCombat = CombatModeObserve(server, AIEdge.ObserveAnyThreat(server, player, o.enemies, Settings().combatRange) || CombatScriptRangedOpenAny(now), now, "watch");   // 재실기 결함 1: an open-line straight shooter
            string curKeyW = AIBody.Current?.Key ?? "";
            foreach (var e in o.enemies)
            {
                if (!_seenEnemies.Contains(e.entity))
                {
                    _seenEnemies.Add(e.entity);
                    if (curKeyW != "attack:" + e.entity.Index) { PrepChanged(PrepChange.NewEnemy, "new enemy observed", now); MarkIssue("새 적 보임"); _needCall = true; _needReason = $"새 적 보임({e.id} {e.dist:F1}칸{(e.dist > Settings().combatRange ? $", 아직 {Settings().combatRange:F0}칸 밖" : "")})"; }
                }
            }
            // an enemy that was in view at the last call is gone (dead or out of view)
            foreach (var kv in new List<KeyValuePair<Entity, ObjectID>>(_callEnemies))
            {
                if (o.enemies.Exists(x => x.entity == kv.Key && x.dist <= Settings().combatRange + 4f)) continue;
                _callEnemies.Remove(kv.Key);
                if (curKeyW == "attack:" + kv.Key.Index) continue; // the attack skill reports its own target
                PrepChanged(PrepChange.EnemyGone, "enemy observation changed", now);
                _needCall = true; _needReason = $"적 사라짐({kv.Value})";
            }
            int drop = _inCombat ? Settings().combatHpDropTrigger : Settings().hpDropTrigger;
            if (_hpAtLastCall > 0 && AIVitals.LostSince(_hpAtLastCall, o.health) >= drop)   // 합치기 전 수정 6: no hit when the max came down
            {
                _needCall = true; _needReason = $"체력 감소({_hpAtLastCall}→{o.health})"; S._needEmergency = true; MarkIssue("체력 감소");
            }
        }

        // nothing running: the watch above does not run, so look for enemies within combatRange here (light query) —
        // otherwise an idle AI keeps the combat state of its last call while enemies walk up to it
        if (!running && now - _lastWatch >= 0.25f)
        {
            _lastWatch = now;
            var threats = new HashSet<Entity>();
            // 전투-동료보호: out to the view's corner, so an enemy after the host / a mate in view starts the mode while idle too
            // (beyond the combat range ObserveThreat checks only that guard rule)
            float2 vh = AIVision.HalfExtents();
            foreach (var enemy in EnemiesWithin(server, player, math.max(Settings().combatRange, math.length(vh))))
                if (AIEdge.ObserveThreat(server, player, enemy.e, enemy.id, server.EntityManager.GetComponentData<LocalTransform>(enemy.e).Position, enemy.d, Settings().combatRange)) threats.Add(enemy.e);
            _inCombat = CombatModeObserve(server, threats.Count > 0 || CombatScriptRangedOpenAny(now), now, "idle watch");   // 재실기 결함 1   // 전투 선택지정비: the combat mode
            if (S.Preparation != null && S.Preparation.Observation != null && !S.Preparation.Threats.SetEquals(threats))
                PrepChanged(PrepChange.ThreatSet, "idle threat set changed", now);
            if (Goal.kind == GoalKind.None) NoGoalWatch(server, player, hpNow);
        }

        // 코어-안전지대 단계 3: a newly broken part of the base edge (in view) is a trigger for the action model (repair
        // options come with the facts); checked once a second while a plan is set and a goal runs
        if (AIEdge.PlanActive)   // 재검수 R1: also with no goal (an issue trigger)
        {
            string br = null;
            try { br = AIEdge.NewBreach(server, player, now); } catch (Exception e) { AIPlayerSpikeMod.LogError("brain: breach check failed", e); }
            // review S4: a reason already waiting gets the breach added (it was dropped while the count moved on)
            if (br != null) { _needReason = _needCall ? AIBaseGuard.AddReason(_needReason, br) : br; S._needBreach = true; _needCall = true; MarkIssue("기지 둘레 부서짐"); }
        }

        // Combat (an enemy within combatRange): ask again as soon as the previous answer is in — one request in flight per
        // character, no floor and no per-minute cap (user decisions 2026-11-04 "as fast as practical", 2026-11-08 caps
        // removed). Peaceful time keeps the triggers above.
        CombatTrack(now, _inCombat, "적이 범위 밖");
        if (running && _inCombat && !_needCall && Settings().combatContinuous) { _needCall = true; _needReason = "전투 중 계속 다시 판단"; }

        if (S.Preparation != null)
        {
            var preparing = S.Preparation;
            int drop = _inCombat ? Settings().combatHpDropTrigger : Settings().hpDropTrigger;
            // D1: which change of danger; AIPrepRestart decides whether it drops the preparation or the preparation goes on
            // 재검수 1b N1: a fight starting or ending is seen whatever the preparation observed so far (DangerChange); 검수 1 M1: the
            // health of the stage-1 observation
            var dangerObs = DangerObservation(preparing);
            var change = DangerChange(preparing, S._urgentCharge, S._needBreach, _inCombat, dangerObs != null && AIVitals.LostSince(dangerObs.health, hpNow) >= drop,
                S._needEmergency, preparing.NeedReason != _needReason);
            if (!PrepChanged(change, "danger changed while preparing", now)) { using (AIFrameProf.S("prep")) StepPreparation(server, player, now); return; }
        }

        if (_needCall && blastWait) return;   // 폭발 벽 2차 2-5: the call waits (_needCall stays: asked as soon as the wait ends)
        if (!_needCall || (now < _retryAt && !(S._urgentCharge && AIRunGate.UrgentMayBypassRetry(S._failKind)))) return;
        // 2026-11-08 user decision (항목6): with no goal and nothing running, the model is asked only for
        // an issue trigger (AIRunGate.IdleIssueTriggers), combat, an emergency or a charge; no periodic "할 일 없음" re-ask.
        // The issue state is a flag set at the trigger and kept through retries/discarded answers until an answer is
        // taken; tree/menu navigation follows the ordinary rules (검수 B1).
        // 실기 6 K9: the ① idle work (no goal, IdleInCharge; false with craftscript.off) is let through — it picks from the build.
        if (AIRunGate.IdleHold(running, Goal.kind == GoalKind.None, _inCombat,
            S._needEmergency, S._urgentCharge, _issuePending, _treeStepNext, ChoiceViewOpen, IdleInCharge || TidyWaitInCharge))   // 안 쓰는 물건 정리 X2 ⑥: the 정리 전용 대기 too (false off)
        { _needCall = false; S.AskedExecutionRevision = S.ExecutionRevision; return; }
        if (!S._needEmergency && !S._urgentCharge && (IdleRetryHold(now) || TidyWaitRetryHold(now))) return;   // 안 쓰는 물건 정리 X2 ⑥: its own wait (false off)   // 반영 확인 G2-a: the ① idle work's own wait after a stale pick (false with craftscript.off and whenever it is not in charge)
        // 2026-11-08 user decision: no per-minute caps. Out of combat the floors from the last call start stay (a running
        // action minGapSeconds, idle idleGapSeconds); in combat and right after a tree step (expedition/life/bag menu
        // navigation) there is no floor.
        // 검수 S3: a run standing at a block, an end or a branch is a resting body (idle floor), not a moving one.
        bool standing = AIBody.Current is TravelSkill run && !run.Moving;
        float gap = _inCombat || _treeStepNext ? 0f : running && !standing ? Settings().minGapSeconds : Settings().idleGapSeconds;
        if (now - _lastCallStart < gap && !S._urgentCharge) return;   // combat stage 2: a charge anticipation aimed at me asks at once
        if (!ssNow && !CostAllows(now)) return;   // 채집 스크립트: a pick costs nothing
        S._reqUrgentNext = S._urgentCharge;
        if (S._urgentCharge) AIPlayerSpikeMod.Log($"DECISION urgent send ({now - S._urgentAt:F2}s after the anticipation was seen, {now - _lastCallStart:F2}s after the last call start)");
        S._urgentCharge = false;
        Send(server, player, now, _needReason, false, S._needEmergency, S._needBreach);
    }

    // 항목6: while a run moves, resource sightings are the call triggers (relevant at once, common kinds by their interval).
    // 재검수 R1: idle with no goal — a new enemy anywhere in view and a health drop are issue triggers (in-range
    // threats and hits already start self-defence).
    private static void NoGoalWatch(World server, Entity player, int hpNow)
    {
        if (AITestControl.Held) return;   // TEST ONLY /ai hold: no issue marks (the brain tick is also blocked)
        var me = AIBody.Pos(server, player);
        foreach (var enemy in EnemiesWithin(server, player, 40f))
        {
            var p = server.EntityManager.GetComponentData<LocalTransform>(enemy.e).Position;
            if (!AIVision.CanSee(me, p.xz) || !_seenEnemies.Add(enemy.e)) continue;
            MarkIssue("새 적 보임"); _needCall = true; _needReason = $"새 적 보임({enemy.id} {enemy.d:F1}칸, 목표 없음)";
        }
        if (_hpAtLastCall <= 0) _hpAtLastCall = hpNow;
        else if (AIVitals.LostSince(_hpAtLastCall, hpNow) >= Settings().hpDropTrigger)
        { MarkIssue("체력 감소"); _needCall = true; _needReason = $"체력 감소({_hpAtLastCall}→{hpNow}, 목표 없음)"; _hpAtLastCall = hpNow; }
    }

    private static void TravelWatch(World server, AIObservation o, float now)
    {
        if (AITestControl.Held) return;   // TEST ONLY /ai hold: no resource-sighting call (the brain tick is also blocked)
        var visible = new List<(string item, int x, int y)>();
        foreach (var w in o.wallTiles)
        {
            ObjectID id = ObjectID.None;
            if (w.ore) TryOreObject(server, w.oreTileset, out id);
            if (id == ObjectID.None && AIWallData.TryGet(server, w.tileset, out _, out _, out ObjectID wallItem)) id = wallItem;
            if (id != ObjectID.None) visible.Add((id.ToString(), w.p.x, w.p.y));
        }
        foreach (var root in o.rootTiles) visible.Add((ObjectID.Wood.ToString(), root.p.x, root.p.y));
        foreach (var item in o.items) { var t = AIBody.TileOf(item.pos); visible.Add((item.id.ToString(), t.x, t.y)); }
        // 사실 수정 2026-11-09 (재실기 #486 LarvaHiveBossStatue): an object no choice can break (a boss statue, a station) is no resource sighting
        foreach (var obj in o.objects) { if (!obj.breakable) continue; var t = AIBody.TileOf(obj.pos); visible.Add((obj.id.ToString(), t.x, t.y)); }
        var reasons = AIExpedition.TravelSightings(now, visible);
        if (reasons.Count > 0)
        {
            string why = "이동 중 " + string.Join("; ", reasons);
            _needReason = _needCall ? _needReason + "; " + why : why; _needCall = true;
        }
    }
    private static bool CostAllows(float now)
    {
        var u = Usage();
        if (u.usd >= Settings().monthlyCapUsd)
        {
            AIPlayerSpikeMod.Log($"COST cap reached: ${u.usd:F4} >= ${Settings().monthlyCapUsd}; new decision calls suspended, selected action retained");
            AIPlayerSpikeMod.Reply($"AI: 이달 Decisions 비용 상한(${Settings().monthlyCapUsd:F0})에 닿아 새 판단 호출을 쉽니다. 선택한 동작과 목표는 유지합니다.", ChatKind.Error);
            _retryAt = now + 30f; // Keep the spending limit and the selected body action.
            return false;
        }
        return true;
    }

    // Combat stage 2 (work/2026-11/2026-11-05-전투-적용-계획.md "지연 경로"): a charging enemy started its anticipation aimed
    // at this character. The request in flight was built without it: drop it and ask again at once with the new
    // observation (one request per character stays; the floor between calls is bypassed for this one call). The
    // program does not move by itself: it only asks sooner (pol.combat-no-auto-dodge).
    // Review: only when the charger is within the close-fight range, where its observation and options are in the input
    // (FindBrute); from farther the anticipation waits while that charge is on and asks once it is in range
    // (AIRunGate.ChargeAsk). HEAD decision 2026-11-05 (1): the waiting switch (a model choice held for the motion
    // boundary) is not dropped here; the urgent answer settles it by the one-owner rule (ApplyOrHold).
    private static readonly List<AIChargeWatch.Anticipation> _antNew = new List<AIChargeWatch.Anticipation>();
    private static void ChargeTrigger(World server, Entity player, float now)
    {
        int seen = S._chargeSeen;
        _antNew.Clear();
        AIChargeWatch.NewAnticipations(player, ref seen, _antNew);
        S._chargeSeen = seen;
        foreach (var a in _antNew) S._chargePend.Add(a);
        if (S._chargePend.Count == 0) return;
        var em = server.EntityManager;
        float3 mp = em.GetComponentData<LocalTransform>(player).Position;
        V2 me = new V2(mp.x, mp.z);
        float range = Settings().combatRange;
        bool fire = false; int bIdx = 0, bN = 0; float bAt = 0f, bDist = 0f;
        for (int i = S._chargePend.Count - 1; i >= 0; i--)
        {
            var a = S._chargePend[i];
            bool on = AIChargeWatch.ChargeStillOn(a.brute, a.n, out V2 bp);
            float dist = (bp - me).Len;
            var what = AIRunGate.ChargeAsk(on, dist, range);
            bool fresh = _antNew.Contains(a);
            if (what == AIRunGate.ChargeAskNow.Wait)
            {
                if (fresh) AIPlayerSpikeMod.Log($"DECISION urgent waits: charge anticipation e={a.idx} #{a.n} aimed at me {dist:F1} tiles away (beyond the close-fight range {range:F0}: its facts are not in the input); asking when it is within range");
                continue;
            }
            S._chargePend.RemoveAt(i);
            if (what == AIRunGate.ChargeAskNow.Drop)
            {
                if (!fresh) AIPlayerSpikeMod.Log($"DECISION urgent dropped: charge e={a.idx} #{a.n} ended {(on ? "" : "or left the watch ")}while beyond the close-fight range ({dist:F1} tiles)");
                continue;
            }
            // review-2d1a 좋음-2 (HEAD): the script holds the fight against this brute — it dodges the charge; no call, no cut request
            if (AICombatCommit.TriggerSkips(CombatScriptInCharge, CombatScriptHeld == a.brute)) { AIPlayerSpikeMod.Log($"DECISION urgent skipped: charge anticipation e={a.idx} #{a.n} — the combat script holds this brute (its charge body dodges it; the request in flight is not cut)"); continue; }
            if (!fire || a.at > bAt) { fire = true; bIdx = a.idx; bN = a.n; bAt = a.at; bDist = dist; }
        }
        if (!fire) return;
        string why = AICombatCommit.ChargeReason;   // "긴급: 버섯 야수 돌진 준비 시작(나를 겨눔)" (2d-1a: one text, dropped at the script's hand-back)
        string aborted = "";
        // one anticipation = one event (brute + its start, AIChargeWatch): handled once. The request in flight is dropped
        // only when it was built before the anticipation and is not itself an urgent re-ask (AIRunGate.AbortForAnticipation)
        if (AIRunGate.AbortForAnticipation(_req != null, _reqStart, S._reqUrgent, bAt))
        {
            // the aborted call is billed although its answer is not read: counted with the last call's tokens (estimate)
            int est = S._lastTokens;
            if (est > 0) { AddUsage(est, est * Settings().usdPerMillionInputTokens / 1e6); TokensThisSession += est; }
            S.ChargeAborts++;
            aborted = $"; #{_reqId} in flight {now - _reqStart:F2}s dropped (usage counted ~{est} tokens, estimate)";
            AbortRequest(AIRunGate.AbortForCharge);   // keeps the waiting choices (re-review R1, HEAD decision 1)
        }
        else if (_req != null)
        {
            // kept (sent after it, or an urgent re-ask itself): the next call follows its answer at once with the new state
            _needCall = true; _needReason = why; S._needEmergency = true; S._urgentCharge = true; S._urgentAt = bAt; S.ChargeTriggers++; MarkIssue("긴급");
            AIPlayerSpikeMod.Log($"DECISION urgent: charge anticipation e={bIdx} #{bN}; #{_reqId} {(_reqStart > bAt ? "was sent after it" : "is an urgent re-ask")}, kept; asking again right after its answer");
            return;
        }
        _needCall = true; _needReason = why; S._needEmergency = true; S._urgentCharge = true; S._urgentAt = bAt; S.ChargeTriggers++; MarkIssue("긴급");
        AIPlayerSpikeMod.Log($"DECISION urgent: charge anticipation e={bIdx} #{bN} seen {now - bAt:F2}s ago{aborted}{(_held != null ? $"; held switch #{_heldId} kept (the answer settles it)" : "")}");
    }

    // One fight = from an enemy within combatRange until there is none (or the AI is down / self-defence is over).
    // Logged to measure the combat re-decision rate: calls/min, latency, cost/min (per character).
    private static void CombatTrack(float now, bool inCombat, string why)
    {
        var s = S;
        if (inCombat == s._cOn) return;
        if (inCombat)
        {
            s._cOn = true; s._cStart = now; s._cCalls0 = Calls; s._cLat0 = Latencies.Count; s._cTok0 = TokensThisSession; s._cN++;
            s._cSw0 = s.Switches; s._cSwB0 = s.SwitchBoundary; s._cSwE0 = s.SwitchEmergency; s._cSwM0 = s.SwitchMid; s._cSwS0 = s.SwitchShort; s._cSwI0 = s.SwitchIdle;
            s._cHeld0 = s.Held; s._cHeldDrop0 = s.HeldDropped; s._cCont0 = s.ContinueChosen; s._cKills0 = s.Kills; s._cDowns0 = AIVitals.Downs; s._cPrep0 = s.PrepMs.Count;
            s._cHp0 = AIVitals.LastHp; s._cRev0 = s.Reversals;
            // N11 (재실기 2026-11-09): the entry reason and the enemy (the combat entry rule's branch, AIEdge.ThreatWhyNow)
            string entry = AIEdge.ThreatWhyNow(2f);
            AIPlayerSpikeMod.Log($"COMBAT #{s._cN} start: {(entry == "" ? $"a combat threat within {Settings().combatRange:F0} tiles (reason not recorded)" : $"combat threat within {Settings().combatRange:F0} tiles — {entry}")} (no re-decision floor or per-minute cap, continuous {Settings().combatContinuous})");
            return;
        }
        s._cOn = false;
        float dur = now - s._cStart;
        int calls = Calls - s._cCalls0;
        var lat = new List<float>();
        for (int i = s._cLat0; i < Latencies.Count; i++) lat.Add(Latencies[i]);
        lat.Sort();
        long tok = TokensThisSession - s._cTok0;
        double usd = tok * Settings().usdPerMillionInputTokens / 1e6;
        float min = Mathf.Max(dur, 0.001f) / 60f;
        string L(float q) => lat.Count == 0 ? "-" : lat[Mathf.Clamp(Mathf.CeilToInt(q * lat.Count) - 1, 0, lat.Count - 1)].ToString("F2");
        AIPlayerSpikeMod.Log($"COMBAT #{s._cN} end ({why}): {dur:F1}s, calls {calls} ({calls / min:F0}/min), answers {lat.Count}, latency p50 {L(0.5f)}s p95 {L(0.95f)}s max {L(1f)}s, tokens {tok} (${usd:F5}, ${usd / min:F5}/min)");
        var prep = new List<float>();
        for (int i = s._cPrep0; i < s.PrepMs.Count; i++) prep.Add(s.PrepMs[i]);
        prep.Sort();
        string Pp(float q) => prep.Count == 0 ? "-" : prep[Mathf.Clamp(Mathf.CeilToInt(q * prep.Count) - 1, 0, prep.Count - 1)].ToString("F1");
        // similar-option switches: between the movement options (keep away, retreat, walk/dig somewhere)
        // review F4: the short close-fight actions applied at once by design are counted apart (they are not MID-MOTION and
        // not "between movement options", the indicators of switches that did not wait / flip-flopped)
        int similar = 0, shortMoves = 0;
        foreach (var w in s._switches) if (w.t >= s._cStart) { if (AIRunGate.SimilarMove(IsMove(w.from), w.toKind, w.how)) similar++; else if (AIRunGate.ShortMove(IsMove(w.from), w.toKind, w.how)) shortMoves++; }
        AIPlayerSpikeMod.Log($"COMBAT #{s._cN} result: switches {s.Switches - s._cSw0} (at boundary {s.SwitchBoundary - s._cSwB0}, emergency {s.SwitchEmergency - s._cSwE0}, MID-MOTION {s.SwitchMid - s._cSwM0}, short actions at once {s.SwitchShort - s._cSwS0}; reversals {s.Reversals - s._cRev0}; between movement options {similar}, between short moves {shortMoves}), started from idle {s.SwitchIdle - s._cSwI0}, held for boundary {s.Held - s._cHeld0} (dropped {s.HeldDropped - s._cHeldDrop0}), chose 'continue' {s.ContinueChosen - s._cCont0}; kills {s.Kills - s._cKills0}, hp {s._cHp0}->{AIVitals.LastHp}, downs {AIVitals.Downs - s._cDowns0}; prep ms p50 {Pp(0.5f)} p95 {Pp(0.95f)} max {Pp(1f)} (n {prep.Count}); {AIPerf.HitchNote(s._cStart, now)}");
        // combat stage 2: what happened to the answers (session totals; differences between two lines give one fight)
        AIPlayerSpikeMod.Log($"COMBAT #{s._cN} answers (session totals): received {s.AnsReceived}, started {s.AnsStarted}, continued {s.AnsContinued}, queued next swing {s.AnsQueued}, held {s.Held} (replaced {s.AnsHeldReplaced}, dropped {s.HeldDropped}), discarded {s.Discarded}, failed calls {s.Failed}; charge anticipation triggers {s.ChargeTriggers}, requests dropped for one {s.ChargeAborts}");
    }

    private static bool IsMove(string skillName) => skillName == "거리 벌리기" || skillName == "물러나기" || skillName == "걷기" || skillName == "파들어가기" || skillName == "짧은 이동" || skillName == "사거리까지 접근";
    // Combat stage 2: by the candidate kind, not by the first words of its text (IsMoveDesc read "거리 벌리기", "물러나기",
    // "탐험 이동", "파 들어가기", "기억한 목표", "동료", "호스트"). Same moves: away, retreat, explore, dig (dig toward
    // a target, remembered ore, explore dig, toward the host), follow; plus the new step and approach. Two differences from
    // the text rule: "동료 돕기(공격)" (an attack) is no longer counted as a move, and the close-fight break-off option
    // (its text starts "싸움을 끊고…") is counted when its kind is a move.
    private static bool IsMoveKind(string kind) => AIRunGate.IsMoveKind(kind);

    // Monthly cost cap, without side effects (the prefetch only asks when it allows). The per-minute call caps
    // (maxCallsPerMinute, combatMaxCallsPerMinute) were removed by the 2026-11-08 user decision.
    private static bool CallBudgetOk(float now) => Usage().usd < Settings().monthlyCapUsd;

    // ------------------------------------------------------------------ motion boundaries (HEAD decision 2026-11-04)
    // Decisions is asked as fast as before; a chosen switch to another action starts only at a natural breakpoint of the
    // running motion (AIMotion: the game's swing cooldown timer, a one-tile step, eating until eaten). Bypassed at once
    // by emergencies: a big health drop, a new enemy right next to the AI, the running skill ending (target dead or gone,
    // failure). Choosing the running action again ("continue") cancels a waiting switch.
    private const float MaxHoldSeconds = 2f;   // safety only: no motion of ours lasts longer (eating ~1.5 s)
    private const float AdjacentTiles = 1.5f;
    // "A new enemy right next to the AI" is an emergency only when the answer was made without knowing that enemy was
    // close: it was not within this many tiles in the request's input. In a swarm the same three or four enemies step
    // in and out of 1.5 tiles all the time; each re-entry counted as "new" (7 of 9 emergencies in Gemini's 26.7 s fight,
    // ai2 stab5), and each one switched at once. An enemy 4+ tiles away cannot reach 1.5 tiles within one ~0.3 s call.
    private const float KnownNearTiles = 4f;
    private static AICandidate _held { get => S._held; set => S._held = value; }
    private static int _heldId { get => S._heldId; set => S._heldId = value; }
    private static int _heldRev { get => S._heldRev; set => S._heldRev = value; }
    private static float _heldAt { get => S._heldAt; set => S._heldAt = value; }
    private static float _heldReqStart { get => S._heldReqStart; set => S._heldReqStart = value; }
    private static int _reqHp { get => S._reqHp; set => S._reqHp = value; }
    // TEST ONLY (review-2d1a-4 중-3): a test command set the health (hp N / hp onehit / wait onehit) — the health the decision
    // model's '체력 감소' triggers compare with (the last call's, the request in flight's) is set to it too, so the set health is
    // not read as a loss when hold is let go. Only references already held (> 0) are moved; none is made.
    internal static void TestHpBaseline(int hp) { if (_hpAtLastCall > 0) _hpAtLastCall = hp; if (_reqHp > 0) _reqHp = hp; }
    private static HashSet<Entity> _reqAdjacent => S._reqAdjacent;
    private static float _lastEmergencyCheck { get => S._lastEmergencyCheck; set => S._lastEmergencyCheck = value; }

    private static bool IsEmergencyTrigger(string t) => AIOutcomes.EmergencyText(t);
    // refactor S2b: the flag decides; with the test switch, the sentence is compared (EMERGENCY-MISMATCH)
    private static bool EmergencyRule(string trigger, bool flag)
    {
        if (AITestSwitches.Test)
        {
            string mm = AIOutcomes.Mismatch("emergency", IsEmergencyTrigger(trigger), flag, $"trigger='{Trim(trigger, 80)}'");
            if (mm != null) AIPlayerSpikeMod.Log("EMERGENCY-MISMATCH " + mm);
        }
        return flag;
    }

    // Enemies within `r` tiles (light query: enemies only, no tiles/items/objects).
    private static List<(Entity e, ObjectID id, float d)> EnemiesWithin(World server, Entity player, float r)
    {
        var res = new List<(Entity, ObjectID, float)>();
        var em = server.EntityManager;
        float3 me = em.GetComponentData<LocalTransform>(player).Position;
        using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<EnemyCD>(), ComponentType.ReadOnly<HealthCD>(), ComponentType.ReadOnly<LocalTransform>()))
        using (var ents = q.ToEntityArray(Unity.Collections.Allocator.Temp))
            foreach (var e in ents)
            {
                if (em.GetComponentData<HealthCD>(e).health <= 0) continue;
                float d = math.distance(em.GetComponentData<LocalTransform>(e).Position.xz, me.xz);
                if (d <= r) res.Add((e, em.HasComponent<ObjectDataCD>(e) ? em.GetComponentData<ObjectDataCD>(e).objectID : ObjectID.None, d));
            }
        return res;
    }

    // An emergency since the last request was sent: a big health drop, or a new enemy right next to the AI. null if none.
    private static string EmergencyNow(World server, Entity player, int hpNow)
    {
        if (_reqHp > 0 && AIVitals.LostSince(_reqHp, hpNow) >= Settings().combatHpDropTrigger) return $"긴급: 체력 감소({_reqHp}→{hpNow})";
        foreach (var a in EnemiesWithin(server, player, AdjacentTiles))
            if (!_reqAdjacent.Contains(a.e)) return $"긴급: 새 적 {a.id}이(가) 바로 옆({a.d:F1}칸)";
        return null;
    }

    private static string Who(AICandidate c) => c.kind == "continue" ? "계속" : Trim(c.desc, 24);

    // An answer to apply now: the same action continues; a switch waits for the motion boundary unless the request was
    // about an emergency or nothing is in mid-motion.
    private static void ApplyOrHold(World server, Entity player, float now, AICandidate c, string head)
    {
        // Navigation does not become a held physical switch or wait for a swing/path boundary. Apply revokes older
        // pending choice authority while the current valid body action keeps running.
        if (c.kind == "inventory_menu")
        {
            Applied++;
            SceneEvent("apply", AIScene.F("outcome", "Menu"), AIScene.F("kind", c.kind), AIScene.F("key", c.key ?? ""));   // scene replay 5절
            AIPlayerSpikeMod.Log($"{head} MENU (body action retained)");
            Apply(server, player, now, c);
            return;
        }
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        // combat stage 2: the rule is AIRunGate (Unity-free, core-tests RunGateTests). The emergency flag is read only where
        // the old code read it (a switch of a long action in mid-motion); a short close-fight action applies at once.
        bool shortKind = AIRunGate.IsShort(c.kind);
        var outc = AIRunGate.Decide(c.kind, c.key, c.run, cur != null, cur?.Run ?? 0, cur?.Key ?? "", AIMotion.AtBoundary, false);
        if (outc == AnswerOutcome.Hold && EmergencyRule(_reqTrigger, S._reqEmergency)) outc = AIRunGate.Decide(c.kind, c.key, c.run, cur != null, cur?.Run ?? 0, cur?.Key ?? "", AIMotion.AtBoundary, true);
        SceneEvent("apply", AIScene.F("outcome", outc.ToString()), AIScene.F("kind", c.kind ?? ""), AIScene.F("key", c.key ?? ""));   // scene replay 5절
        if (outc == AnswerOutcome.StaleContinue)
        {
            // cannot happen after StaleReason (ContinueStale checks the run), kept so the rule's answer is always obeyed
            Discarded++;
            AIPlayerSpikeMod.Log($"{head} DISCARD: {AIRunGate.ContinueStale(c.run, cur != null, cur?.Run ?? 0, c.key, cur?.Key ?? "")}");
            _needCall = true; _needReason = "이전 답 버림(계속하라던 실행이 끝남)";
            return;
        }
        // an answer that is applied, continued, held or queued is newer than a queued next swing of another choice
        if (S._nextHit != null && !(outc == AnswerOutcome.Continue && c.kind == "continue"))
        { AIPlayerSpikeMod.Log($"DECISION #{S._nextHitId} next swing {(outc == AnswerOutcome.QueueAfter ? "replaced" : "dropped")} (#{_reqId} chose {c.key})"); S._nextHit = null; S._nextHitFor = null; }
        if (outc == AnswerOutcome.QueueAfter)
        {
            if (_held != null) { HeldDropped++; AIPlayerSpikeMod.Log($"DECISION #{_heldId} held switch replaced by #{_reqId} (next swing)"); _held = null; }
            S._nextHit = c; S._nextHitFor = cur; S._nextHitId = _reqId; S._nextHitReq = _reqStart; S._nextHitRev = _reqRev;
            S.AnsQueued++;
            AIPlayerSpikeMod.Log($"{head} QUEUED (next swing: starts as a new run when run #{cur?.Run} '{cur?.Key}' is over)");
            return;
        }
        if (outc == AnswerOutcome.Continue)
        {
            Applied++; S.AnsContinued++;
            ContinueChosen++;
            if (_held != null) { HeldDropped++; AIPlayerSpikeMod.Log($"DECISION #{_heldId} held switch dropped (#{_reqId} chose the running action again): {Trim(_held.desc, 60)}"); _held = null; }
            AIPlayerSpikeMod.Log($"{head} APPLY");
            Apply(server, player, now, c);
            return;
        }
        if (outc == AnswerOutcome.Hold)
        {
            if (_held != null) { HeldDropped++; S.AnsHeldReplaced++; AIPlayerSpikeMod.Log($"DECISION #{_heldId} held switch replaced by #{_reqId}"); }
            _held = c; _heldId = _reqId; _heldAt = now; _heldReqStart = _reqStart; _heldRev = _reqRev;
            Held++;
            AIPlayerSpikeMod.Log($"{head} HOLD until the motion boundary ({AIMotion.Mid})");
            return;
        }
        // one owner: an older waiting switch does not outlive a newer answer that is applied now (before, an emergency
        // answer applied mid-motion left it, and it replaced the newer action at the next boundary)
        if (_held != null) { HeldDropped++; S.AnsHeldReplaced++; AIPlayerSpikeMod.Log($"DECISION #{_heldId} held switch replaced by #{_reqId} (applied at once)"); _held = null; }
        Applied++; S.AnsStarted++;
        AIPlayerSpikeMod.Log($"{head} APPLY{(cur == null ? "" : shortKind && !AIMotion.AtBoundary && !S._reqEmergency ? $" (short action, at once: {AIMotion.Mid})" : S._reqEmergency ? $" (emergency: {_reqTrigger})" : " (at motion boundary)")}");
        // review F4: a short action applied at once mid-motion is "short" also when the request was an emergency (it would
        // have been applied at once anyway; counted apart from MID-MOTION and emergency)
        Switch(server, player, now, c, cur == null ? "idle" : shortKind && !AIMotion.AtBoundary ? "short" : S._reqEmergency ? "emergency" : "boundary");
    }

    private static void TryApplyHeld(World server, Entity player, float now)
    {
        var c = _held;
        string stale = _heldRev != Revision ? $"목표가 바뀜(rev {_heldRev}→{Revision})" : StaleReason(server, player, now, c, now - _heldReqStart, _heldRev);
        if (stale != null)
        {
            HeldDropped++;
            AIPlayerSpikeMod.Log($"DECISION #{_heldId} held switch dropped ({stale}): {Trim(c.desc, 60)}");
            _held = null;
            _needCall = true; _needReason = "기다리던 바꾸기 버림(" + stale + ")";
            return;
        }
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        string how = AIRunGate.HeldApplyNow(cur != null, AIMotion.AtBoundary, now - _heldAt, MaxHoldSeconds);
        if (how == null) return;
        _held = null;
        Applied++; S.AnsStarted++;
        AIPlayerSpikeMod.Log($"DECISION #{_heldId} held switch APPLY ({how}) {now - _heldAt:F2}s after the answer: {Trim(c.desc, 80)}");
        Switch(server, player, now, c, how);
    }

    // Starts the chosen other action and counts the switch (how: boundary | emergency | idle | timeout | short).
    private static void Switch(World server, Entity player, float now, AICandidate c, string how)
    {
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        if (cur != null && c.kind != "continue" && c.key != cur.Key)
        {
            // review F4: AIRunGate.SwitchClass — a short close-fight action applied at once by design is "short", not MID-MOTION
            string cls = AIRunGate.SwitchClass(how, AIMotion.AtBoundary);
            bool mid = cls == "mid";
            Switches++;
            S._left.RemoveAll(x => now - x.t > 3f);
            bool back = S._left.Exists(x => x.key == c.key);
            if (back) S.Reversals++;
            S._left.Add((cur.Key, now));
            if (cls == "emergency") SwitchEmergency++; else if (cls == "short") SwitchShort++; else if (mid) SwitchMid++; else SwitchBoundary++;
            S._switches.Add((now, cur.Name, Who(c), now - cur.StartTime, how, c.kind, AIRunGate.KindOfKey(cur.Key)));
            while (S._switches.Count > 0 && now - S._switches[0].t > 20f) S._switches.RemoveAt(0);
            AIPlayerSpikeMod.Log($"SWITCH {cur.Name}({cur.Key}, ran {now - cur.StartTime:F2}s) -> {c.kind}({c.key}) at {how}{(back ? " REVERSAL (back to an action left < 3 s ago)" : "")}{(mid ? " MID-MOTION: " + AIMotion.Mid : cls == "short" && !AIMotion.AtBoundary ? " (short action at once by design: " + AIMotion.Mid + ")" : "")}; swing left {AIMotion.SwingLeft:F2}s");
        }
        else if (cur == null) SwitchIdle++;
        Apply(server, player, now, c);
    }

    // Recent switches of this character (last 10 s) for the decision input: what was started, how long it ran.
    // In the close fight with a charger the switches between two short actions carry no restart sentence (HEAD decision
    // 2026-11-05 2, AIRunGate.SwitchHistoryText); every other input keeps the line as before.
    private static readonly List<(string from, string fromKind, string to, string toKind, float ran)> _swh = new List<(string, string, string, string, float)>();
    private static string SwitchHistory(float now, bool closeFightWithCharger)
    {
        _swh.Clear();
        foreach (var s in S._switches) if (now - s.t <= 10f) _swh.Add((s.from, s.fromKind, s.to, s.toKind, s.ran));
        return AIRunGate.SwitchHistoryText(_swh, closeFightWithCharger);
    }

    // Combat stage 2 (HEAD review item 9): the "hit again" answer queued while a swing ran — the swing is over: start the
    // next one as a new run (if the target is still there), so the next swing does not wait for another round trip.
    private static void ApplyNextHit(World server, Entity player, float now)
    {
        var c = S._nextHit; int id = S._nextHitId; float age = now - S._nextHitReq; int rev = S._nextHitRev;
        S._nextHit = null; S._nextHitFor = null;
        if (c == null) return;
        string stale = rev != Revision ? $"목표가 바뀜(rev {rev}→{Revision})" : StaleReason(server, player, now, c, age, rev);
        if (stale != null) { AIPlayerSpikeMod.Log($"DECISION #{id} next swing not started ({stale}); deciding again"); _needCall = true; _needReason = "다음 휘두르기 못 함(" + stale + ")"; return; }
        Applied++; S.AnsStarted++;
        AIPlayerSpikeMod.Log($"DECISION #{id} next swing APPLY at the end of the previous swing ({age:F2}s after asking)");
        Apply(server, player, now, c);
    }

    // The skill the prefetch was for ended as done: start the answer Decisions already gave, if still valid.
    private static void ApplyQueued(World server, Entity player, float now)
    {
        var c = _queued; int id = _queuedId; float age = now - _queuedReqStart; int rev = _queuedRev;
        _queued = null; _queuedFor = null;
        if (c == null) return;
        string stale = rev != Revision ? $"목표가 바뀜(rev {rev}→{Revision})" : StaleReason(server, player, now, c, age, rev);
        if (stale != null)
        {
            PrefetchDropped++;
            AIPlayerSpikeMod.Log($"DECISION #{id} queued answer not used ({stale}); deciding again");
            _needCall = true; _needReason = "미리 받은 답이 맞지 않음(" + stale + ")";
            return;
        }
        PrefetchUsed++;
        Applied++; S.AnsStarted++;
        AIPlayerSpikeMod.Log($"DECISION #{id} queued answer APPLY at skill end ({age:F2}s after asking): {Trim(c.desc, 80)}");
        _needCall = false;
        Apply(server, player, now, c);
    }

    // ------------------------------------------------------------------ self-defence (no goal)

    internal static bool _sd { get => S._sd; set => S._sd = value; }
    private static float _sdStart { get => S._sdStart; set => S._sdStart = value; }
    private static float _sdLastThreat { get => S._sdLastThreat; set => S._sdLastThreat = value; }
    private static float _sdLastCheck { get => S._sdLastCheck; set => S._sdLastCheck = value; }
    private static int _sdCalls0 { get => S._sdCalls0; set => S._sdCalls0 = value; }
    private static int _sdHp0 { get => S._sdHp0; set => S._sdHp0 = value; }
    private static int _sdDowns0 { get => S._sdDowns0; set => S._sdDowns0 = value; }
    private static int _sdEpisodes { get => S._sdEpisodes; set => S._sdEpisodes = value; }
    private static string _sdWhy { get => S._sdWhy; set => S._sdWhy = value; }

    // Returns true while a self-defence episode runs (the normal decision loop then runs with combat candidates only).
    private static bool SelfDefence(World server, Entity player, float now)
    {
        if (now - _sdLastCheck < 0.5f) return _sd;
        if (AITestControl.Held) return _sd;   // TEST ONLY /ai hold: no episode start or end (no call mark, no soft stop of a body action)
        _sdLastCheck = now;
        var em = server.EntityManager;
        int hp = em.HasComponent<HealthCD>(player) ? em.GetComponentData<HealthCD>(player).health : 1;
        if (hp <= 0) return _sd;   // down: keep the episode state; the normal loop pauses while down
        var o = AIObservation.Take(server, player, false);
        // 코어-안전지대 단계 3 / combat entry 2026-11-09: a threat is an enemy within range that noticed this AI (targets it with
        // a known way or a hit across, or could be the one hitting it: AIBaseGuard.IsCombatThreat); one behind walls or a
        // closed door, or one that has not noticed the AI, neither starts nor keeps the episode (단계 1 M4c: 287 calls in
        // 100 s against an enemy behind a fence). The episode rule is AIBaseGuard.DefenceStep (its hurt rule unchanged).
        var near = o.enemies.Find(e => AIEdge.ObserveThreat(server, player, e.entity, e.id, e.pos, e.dist, Settings().combatRange));
        bool hurt = AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, now);   // 단계 3 recheck R1: a lower max health (hunger) is no hit
        bool on = _sd; float lastThreat = _sdLastThreat;
        // 전투 선택지정비 agreement 4: the combat mode ended on "모두 처치" during this episode → the episode ends with it (no 3 s)
        float sdQuiet = _sd && S._cmAllKilledAt >= _sdStart && !S._cmOn && near == null && !hurt ? 0f : 3f;
        var ev = AIBaseGuard.DefenceStep(ref on, ref lastThreat, near != null, hurt, now, sdQuiet);
        _sdLastThreat = lastThreat;
        if (ev == AIBaseGuard.DefenceEvent.None) return _sd;
        if (ev == AIBaseGuard.DefenceEvent.Started)
        {
            _sd = true; _sdStart = now; _sdCalls0 = Calls; _sdHp0 = hp; _sdDowns0 = AIVitals.Downs; _sdEpisodes++;
            _sdWhy = hurt ? $"체력이 줄어듦({AIVitals.HpChange(1.5f, now)})" : $"적 {near.id}이(가) {near.dist:F1}칸 안으로 옴";
            Revision++;
            _needCall = true; _needReason = "자기 방어: " + _sdWhy; MarkIssue("자기 방어");
            _hpAtLastCall = -1;
            AIPlayerSpikeMod.Log($"SELF-DEFENCE #{_sdEpisodes} start: {_sdWhy}; hp {hp}/{o.maxHealth}; enemies in view {o.enemies.Count} (nearest {(o.enemies.Count > 0 ? $"{o.enemies[0].id} {o.enemies[0].dist:F1}" : "-")})");
            AIPlayerSpikeMod.Reply($"AI 자기 방어 시작: {_sdWhy}", ChatKind.Status);
            AIPlanner.AddEvent($"자기 방어({_sdWhy})");
            return true;
        }
        if (ev == AIBaseGuard.DefenceEvent.Ended)
        {
            // 2026-11-08 user decision: the script ends the episode itself when no threat remains (no goal: no further
            // calls until the next issue). The running body action is left to finish by itself.
            SelfDefenceEnd(server, player, now, "위협 없음", "자기 방어 끝: 위협 없음", "자기 방어 끝: 위협이 보이지 않음(목표 없음)");
            AIPlayerSpikeMod.Log($"SELF-DEFENCE #{_sdEpisodes} end: no threat in view; no goal, so no further decision calls until an issue");
            return false;
        }
        return true;
    }

    // The end of the no-goal self-defence episode: its own (3 s quiet, above) and the one after a brain block (검수 낮-4,
    // AIBrain.CombatAfterBlock) do the same; only the reasons differ.
    private static void SelfDefenceEnd(World server, Entity player, float now, string sdWhy, string modeWhy, string stopWhy)
    {
        _inCombat = false; _sd = false; _sdWhy = sdWhy; _issuePending = false;
        CombatModeEnd(modeWhy);   // 전투 선택지정비: the same 3 s rule; the mode ends with the episode
        // 재검수 R5: with no goal nothing would judge a fight action left running (chase, retreat): stop it softly.
        if (Goal.kind == GoalKind.None && AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running)
            AIBody.Stop(server, player, now, stopWhy);
    }

    // ------------------------------------------------------------------ request

    private static void Send(World server, Entity player, float now, string trigger, bool prefetch = false, bool emergency = false, bool breach = false)
    {
        if (AITestControl.Held) return;   // TEST ONLY /ai hold: no action-model call (the brain tick does not run either)
        if (AIInventoryMenu.Active) prefetch = false; // menu replies belong to the node, not to a physical run ending
        string key = ApiKey();
        if (string.IsNullOrEmpty(key) && StepScriptDecides(prefetch)) key = "";   // 실행 스크립트(채집·①, the area table): no call is made, so no key is needed
        else if (string.IsNullOrEmpty(key))
        {
            AIPlayerSpikeMod.Reply($"AI: {Settings().KeyVariable} 가 없어 판단을 멈춥니다.", ChatKind.Error);
            _retryAt = now + 30f;
            return;
        }
        if (S.Preparation != null) return;
        S.Preparation = new Preparation(server, player, now, trigger, prefetch, emergency, breach, key);
        // 3-지연.md: the time from the answer of the last request to this preparation (-1 when no answer came after it)
        S.Preparation.AnswerGap = S._lastAnswerAt >= 0f && S._lastAnswerAt >= _lastCallStart ? now - S._lastAnswerAt : -1f;
        using (AIFrameProf.S("prep")) StepPreparation(server, player, now);
    }

    private static IEnumerable<int> CompletePreparationSteps(World server, Entity player, float now, Preparation prepared)
    {
        var o = prepared.Observation;
        var cands = prepared.Candidates;
        string trigger = prepared.Trigger, key = prepared.Key;
        bool prefetch = prepared.Prefetch, emergency = prepared.Emergency;
        var prepSw = prepared.Work;
        _prepParts.Clear();
        _prepParts.Add($"frames {prepared.Frames}, wall {(Time.realtimeSinceStartup - prepared.Started) * 1000f:F1}ms, plans {_msPlans:F1} n{_nPlans} cached{_nPlansCached}");
        if (S._cmTrimmed) _prepParts.Add("combat-trim");   // 전투 판단지연 ①: this build left out the non-combat candidate work
        // 이동 공용화 진단 한 줄 (HEAD 결정 2026-11-16, movecommon.on): the gather build's NoWay / Later / digout counts and frames
        if (MoveRulesGather) MoveCommonNoWayLine(prepared.Context, prepared.Frames);
        if (prefetch && (cands.Count < 2 || ((AIGoalKinds.Of(Goal.kind)?.NeedsProgress == true) && !cands.Exists(c => c.progress))
                         || (Goal.kind == GoalKind.Explore && _exploreOptions == 0)))
        {
            // nothing to choose from yet without the running action: decide normally when it ends (the end checks
            // such as "goal stalled" are made then, with the real situation)
            AIPlayerSpikeMod.Log($"BRAIN: prefetch skipped ({cands.Count} candidates without the running action); deciding when it ends");
            yield break;
        }
        // A new request does not revoke an already selected queued action.
        bool goalsAfter;
        using (AIFrameProf.S("goals.after"))   // 모드성능2 R0
        goalsAfter = AIGoals.CheckAfterBuild(server, player, now, new GoalBuildFacts
        {
            HasProgress = cands.Exists(c => c.progress), InCombat = _inCombat, FrontierPending = S._fPending,
            InventorySelectionPending = AIInventoryMenu.Active || AIExpedition.Active || (_building?.Query?.Count ?? 0) > 0,
            ExploreOptions = _exploreOptions, ExploreNoPath = _exploreNoPath, ExploreFrontierNote = _exploreFrontierNote,
            SkippedNote = _skippedNote, PrepNote = _prepNote, GatherFacts = S._gatherFacts,
            BlockNote = _blockNote, FailMemorySeconds = FailMemorySeconds
        });
        if (goalsAfter) yield break;
        yield return R2Split;   // 모드성능2 R2: live-4 cands:assemble>complete:json (the goal check | the script's pick, the catalog check | the input)
        // 채집 스크립트 2026-11-11: while the script is in charge of a gather step this build is not sent — the script picks
        // one of its choices (AIBrain.GatherScript.cs); the next brain tick applies the pick where an answer is handled.
        // The list's "premise lost" report below is not made then: the script asks upward itself, after its own tries.
        if (StepScriptDecides(prefetch) && StepScriptPickSafe(server, player, now, prepared, o, cands)) yield break;
        if (string.IsNullOrEmpty(key)) { _needCall = true; yield break; }   // a build begun under the script and finished outside it (a fight began): asked again the ordinary way
        // 전투 판단지연 ①: a trimmed combat build's catalog is not the field's (no "premise lost" report from it; the next full build checks)
        if (!S._cmTrimmed) AIExpedition.AfterBuild(server, player, cands, S._fPending);
        yield return R2Split;   // 모드성능2 R2
        if (cands.Count < 2)
        {
            _retryAt = now + Settings().waitSeconds;
            _needCall = true;
            yield break;
        }
        if (cands.Count > 255)
        {
            string note = $"직접 선택지가 API 허용량을 넘음({cands.Count}/255). 현재 행동 목록의 추가 세분화가 필요함.";
            if (S.ChoiceLimitNote != note)
            {
                S.ChoiceLimitNote = note;
                AIPlayerSpikeMod.Log("DECISION not sent: " + note);
                AIPlayerSpikeMod.Reply("AI 판단 목록이 너무 큽니다. " + note, ChatKind.Error);
            }
            _needCall = false;
            _retryAt = Time.realtimeSinceStartup + 30f;
            yield break;
        }
        S.ChoiceLimitNote = null;
        _onlyWait = 0;
        trigger = prepared.Trigger;   // D1: an emergency reason kept while preparing (PrepChanged) is this call's reason
        // live-run fix 7: a breach trigger overwritten by a later reason (skill end) still reaches this call
        if (AIEdge.PlanActive) trigger = AIEdge.WithPendingBreach(trigger);
        // FINAL2 T_cut (AIChoiceTails.Cut): the observation-time line and the other lines that bore on no choice in the
        // replay are left out of the decision input (the SEND log line still says the preparation time)
        AIFrameProf.Phase = "complete:input";
        var inputSection = AIFrameProf.S("input.build");   // 모드성능2 R0
        string input = AIChoiceTails.Cut($"관측 시점: 게임 시간 {o.time:F2}초, 경로·후보는 이 관측 위치 기준(준비 경과 {Time.realtimeSinceStartup - o.time:F2}초). 실행 시 실제 대상·경로를 다시 확인한다.\n" + BuildInput(server, player, o, trigger));
        inputSection.Dispose();
        yield return R2Split;   // 모드성능2 R2: the input | the request body (complete:json)
        S.AskedExecutionRevision = S.ExecutionRevision;
        string json = null;
        AIFrameProf.Phase = "complete:json";
        foreach (var part in BuildJsonSteps(input, cands, value => json = value)) yield return part;
        AIFrameProf.Phase = "complete:validate";
        foreach (var step in ValidatePreparation(prepared)) yield return step;
        // 이동 공용화 검수 2 N2 (movecommon.on): the closed ways this build found leave it only now, validated (MoveCommonKeepRounds)
        if (MoveRulesGather) MoveCommonKeepRounds(prepared.Context, prepared.Started);
        AIFrameProf.Phase = "complete:send";
        now = Time.realtimeSinceStartup;
        if (!CostAllows(now)) yield break;
        float prepMs = (float)prepSw.Elapsed.TotalMilliseconds;
        S.PrepMs.Add(prepMs); while (S.PrepMs.Count > 2000) S.PrepMs.RemoveAt(0);

        _reqId++;
        S._reqUrgent = prepared.Urgent; S._reqUrgentNext = false;   // combat stage 2: this request is an urgent re-ask for a charge anticipation
        S.PrepRestarts = 0;   // D1: the restart budget (AIPrepRestart.MaxRestarts) is per request
        _reqStart = now;
        _reqRev = Revision;
        _reqTrigger = trigger;
        S._reqEmergency = emergency || prepared.Emergency;
        _reqCands = cands;
        AIExpedition.LowerSent(cands);   // 항목6: which due common kinds this request offers
        _reqPrefetch = prefetch;
        _prefetchSkillDone = prepared.PrefetchCompleted;
        if (prefetch) Prefetches++;
        _lastCallStart = now;
        _treeStepNext = false;   // the floor-free follow-up of a tree step is this call
        _needCall = prepared.NeedReason != _needReason || prepared.KeptChanges != 0;   // D1: a kept change is asked about next
        _hpAtLastCall = o.health;
        _reqHp = o.health;
        _reqAdjacent.Clear();
        foreach (var e in o.enemies) if (e.dist <= KnownNearTiles) _reqAdjacent.Add(e.entity);
        foreach (var e in o.enemies) _seenEnemies.Add(e.entity);
        _callEnemies.Clear();
        foreach (var e in o.enemies) if (e.dist <= Settings().combatRange && !AIEdge.LastAssessedCannotCome(e.entity)) _callEnemies[e.entity] = e.id;   // only enemies that matter for combat
        Calls++;

        // the whole input and option texts once per 20 s per character in a fight (the SEND line cuts each option at
        // 120 characters, so the facts at the end of an option are otherwise not in the log)
        if (_inCombat && (!_fullLog.TryGetValue(AIAgent.Cur.Id, out float fl) || now - fl >= 20f))
        {
            _fullLog[AIAgent.Cur.Id] = now;
            var fsb = new StringBuilder();
            foreach (var c in cands) fsb.Append($" || {c.value} {c.desc}");
            AIPlayerSpikeMod.Log($"DECISION #{_reqId} FULL input=[{input.Replace('\n', ' ')}] options:{fsb}");   // was #{_reqId + 1}, one too high (_reqId is already this request's)
        }
        if (AITestSwitches.DecisionLog)
        {
            // TEST ONLY: this request's whole input and every option, uncut (AIPlayers/decisionlog.on)
            var fsb = new StringBuilder();
            foreach (var c in cands) fsb.Append($" || {c.value} [{c.kind} {c.key}] {c.desc}");
            AITestSwitches.Write($"DECISION #{_reqId} INPUT{(prefetch ? " (prefetch)" : "")} rev={_reqRev} trigger='{trigger}'{_setLog} running={(AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current.Key : "-")} motion={(AIMotion.AtBoundary ? "boundary" : AIMotion.Mid)} input=[{input.Replace("\n", " ⏎ ")}] options({cands.Count}):{fsb}");
        }
        var sb = new StringBuilder();
        sb.Append($" | options={cands.Count} (full facts in request; decisionlog.on records them)");
        sb.Append(" | " + prepared.Timeline(now));   // 3-지연.md: answer -> preparation -> send
        AIPlayerSpikeMod.Log($"DECISION #{_reqId} SEND{(prefetch ? " (prefetch)" : "")} rev={_reqRev} trigger='{trigger}' goal='{Goal.Text}' candidates={cands.Count} inputChars={input.Length} prep={prepMs:F1}ms[{string.Join(" ", _prepParts)}] motion={(AIMotion.AtBoundary ? "boundary" : AIMotion.Mid)}{_setLog}{(_swarmLog != "" ? $" swarm=[{Trim(_swarmLog, 200)}]" : "")}{(AITeammates.Last.Count > 0 ? $" players=[{Trim(AITeammates.Summary(AITeammates.Last), 240)}]" : "")} ({_objNote}){sb}");

        // scene replay S0 (설계 3판 2.1): this request as a scene (the sent body, its input and choices as legacy text, the
        // sentences other code made that reached the input); queued here, written by the background writer
        CaptureScene(json, input, cands, o.time, now, prepared.Frames, trigger, prefetch, S._reqEmergency, prepared.Context.World);

        try
        {
            using (AIFrameProf.S("decision.post")) _req = AIDecisionsApi.Post(json, key, (int)math.ceil(Settings().timeoutSeconds) + 2);
        }
        catch (Exception e)
        {
            AIPlayerSpikeMod.LogError($"DECISION #{_reqId} send failed", e);
            _req = null;
            CallFailed(server, player, now, "보내기 오류 " + e.GetType().Name, FailKind.Network);
        }
    }

    private static void CaptureScene(string json, string input, List<AICandidate> cands, float tObs, float tSend, int frames, string trigger, bool prefetch, bool emergency, AILiveWorld window)
    {
        try
        {
            // S0 final review S2: the prose list is made only while scenes are recorded (off: only the window's cost is counted)
            var prose = AISceneLog.On ? new List<KeyValuePair<string, string>>() : null;
            void P(string src, string text) { if (prose != null && !string.IsNullOrEmpty(text)) prose.Add(new KeyValuePair<string, string>(src, text)); }
            P("trigger", trigger);
            P("execution", string.IsNullOrEmpty(S.ExecutionReason) ? "" : ExecutionObservation);
            P("blockNote", S._cmTrimmed ? S._cmBlockNote : _blockNote); P("skippedNote", _skippedNote); P("prepNote", _prepNote); P("edgeMoreNote", _edgeMoreNote);
            P("heldNote", S._heldNote); P("sdWhy", _sdWhy); P("goal.note", Goal.note);
            var st = Settings();
            AISceneLog.Capture(json, input, cands, st.model, st.provider, AIAgent.Cur.Id, AIAgent.Cur.Name, _reqId, _reqRev, tObs, tSend, frames, trigger, prefetch, emergency, prose, window);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: capture failed", e); }
    }

    private static void HandleResponse(World server, Entity player, float now)
    {
        var req = _req;
        _req = null;
        float latency = now - _reqStart;
        var reply = AIDecisionsApi.Read(req);   // reads and disposes (refactor S5); logged below in the old order
        long code = reply.Code;
        string text = reply.Text;
        string netErr = reply.NetErr;
        if (_reflex) SetReflex(false, $"response arrived after {latency:F2}s");

        if (!reply.Ok)
        {
            string msg = reply.ErrorMessage;
            AIPlayerSpikeMod.Log($"DECISION #{_reqId} HTTP {code} net='{netErr}' error='{Trim(msg, 2048)}' request='{reply.RequestId}' after {latency:F2}s");
            SceneEvent("answer", AIScene.F("ok", false), AIScene.F("http", code), AIScene.F("latency", latency), AIScene.F("error", Trim(msg ?? "", 300)));
            CallFailed(server, player, now, $"HTTP {code} {Trim(msg, 60)}", AIRunGate.Classify(reply.NetOk, code, false, false, false));
            return;
        }
        if (reply.ParseError != null) AIPlayerSpikeMod.LogError($"DECISION #{_reqId} parse failed", reply.ParseError);
        DAnswer ans = reply.Answer;
        int tokens = reply.Tokens;
        int cached = reply.Cached;
        if (reply.Fallback)
        {
            // JsonUtility left the nested answer empty: the few fields we need were read directly from the text.
            AIPlayerSpikeMod.Log($"DECISION #{_reqId} parsed with fallback reader (JsonUtility gave no answer): type={ans?.type} choice={ans?.choice} tokens={tokens} bodyChars={text.Length}");
        }
        double usd = tokens * Settings().usdPerMillionInputTokens / 1e6;
        AddUsage(tokens, usd);
        if (tokens > 0) S._lastTokens = tokens;
        Latencies.Add(latency);
        TokensThisSession += tokens;

        if (ans == null || ans.type != "choice" || string.IsNullOrEmpty(ans.choice))
        {
            SceneEvent("answer", AIScene.F("ok", false), AIScene.F("http", code), AIScene.F("latency", latency), AIScene.F("type", ans?.type ?? ""), AIScene.F("tokens", tokens));
            AIPlayerSpikeMod.Log($"DECISION #{_reqId} no usable answer (type={ans?.type}) after {latency:F2}s tokens={tokens}; body starts: {Trim(text.Replace('\n', ' '), 300)}");
            CallFailed(server, player, now, ans != null && ans.type == "refusal" ? "거절 답" : "답 없음", ans != null && ans.type == "refusal" ? FailKind.Refusal : FailKind.NoAnswer);
            return;
        }
        _consecutiveFails = 0;
        S.AnsReceived++;
        if (S._blockedSince >= 0f)
        {
            AIPlayerSpikeMod.Log($"DECISION #{_reqId} unblocked: no usable answer for {now - S._blockedSince:F2}s before this one ({S._blockedFails} failed call(s), last cause {S._failKind}); meanwhile the running action went on or the body stood (minimal reflex)");
            S._blockedSince = -1f; S._blockedFails = 0;
        }
        S._failKind = FailKind.None;
        var probs = new List<string>();
        if (ans.probabilities != null)
        {
            var ps = new List<DProb>(ans.probabilities);
            ps.Sort((a, b) => b.probability.CompareTo(a.probability));
            for (int i = 0; i < ps.Count && i < 3; i++) probs.Add($"{ps[i].value}={ps[i].probability:F2}");
        }
        AICandidate chosen = _reqCands?.Find(c => c.value == ans.choice);
        NoProgressNote(server, player, now, chosen);   // 반복오류 2026-11-11: every usable answer goes through the no-progress watch
        SceneEvent("answer", AIScene.F("ok", true), AIScene.F("choice", ans.choice), AIScene.F("kind", chosen?.kind ?? ""),
            AIScene.F("key", chosen?.key ?? ""), AIScene.F("top", string.Join(" ", probs)), AIScene.F("confidence", ans.confidence), AIScene.F("latency", latency),
            AIScene.F("tokens", tokens), AIScene.F("cached", cached));
        CombatChoiceLog(chosen);   // 전투 선택지정비: the combat-mode choice category (실기 성향)
        AIExpedition.LowerAnswered(chosen, now);   // 항목6: offered common kinds not chosen wait longer
        string head = $"DECISION #{_reqId} RESULT choice={ans.choice} ({(chosen != null ? Trim(AIContinueText.ForShow(chosen.desc), 80) : "?")}) top=[{string.Join(", ", probs)}] confidence={ans.confidence:F2} latency={latency:F2}s tokens={tokens} cached={cached} cost=${usd:F6} planner={(AIPlanner.OnTheWay ? "on-the-way" : "none")}";
        if (AITestSwitches.DecisionLog)
        {
            // TEST ONLY: the whole answer (every probability) and what is running when it arrives; what happens to it
            // (APPLY / HOLD / DISCARD / QUEUED) follows as the mirrored DECISION line
            var all = new List<string>();
            if (ans.probabilities != null) { var ps = new List<DProb>(ans.probabilities); ps.Sort((a, b) => b.probability.CompareTo(a.probability)); foreach (var p in ps) all.Add($"{p.value}={p.probability:F3}"); }
            AITestSwitches.Write($"DECISION #{_reqId} ANSWER choice={ans.choice} [{chosen?.kind} {chosen?.key}] probs=[{string.Join(", ", all)}] confidence={ans.confidence:F3} latency={latency:F2}s running={(AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current.Key : "-")}");
        }

        string stale = StaleReason(server, player, now, chosen, latency, _reqRev);
        if (chosen != null && stale == null) _issuePending = false;   // the issue was answered; a failed/discarded answer keeps it
        // scene replay 5절 apply: a stale answer is dropped (the other outcomes are told where they are decided)
        if (stale != null) SceneEvent("apply", AIScene.F("outcome", "Discard"), AIScene.F("kind", chosen?.kind ?? ""), AIScene.F("key", chosen?.key ?? ""), AIScene.F("why", stale));
        else if (_reqPrefetch && chosen != null && chosen.kind != "inventory_menu" && chosen.lifeNav == null && chosen.expeditionNav == null && chosen.kind != "travel_turn")
            SceneEvent("apply", AIScene.F("outcome", "Prefetch"), AIScene.F("kind", chosen.kind ?? ""), AIScene.F("key", chosen.key ?? ""));
        else if (chosen != null && (chosen.lifeNav != null || chosen.expeditionNav != null || chosen.kind == "travel_turn"))
            SceneEvent("apply", AIScene.F("outcome", "Navigate"), AIScene.F("kind", chosen.kind ?? ""), AIScene.F("key", chosen.key ?? ""));
        if (chosen?.expeditionNav != null || chosen?.kind == "travel_turn")
        {
            if (stale == null) Apply(server, player, now, chosen);
            else { _needCall = true; _needReason = stale; }
            return;
        }
        // Navigation is a read-only answer even for a prefetch. It never enters held/queued or body dispatch.
        if (chosen?.lifeNav != null)
        {
            if (stale == null) stale = AILife.Navigate(chosen.lifeNav);
            if (stale == null) { AIInventoryMenu.Reset("생활 목록 경로 선택으로 이전 가방 메뉴 답 무효화"); _treeStepNext = true; }
            _needCall = true;
            _needReason = stale == null ? "생활 목록 경로 변경: " + AILife.Cursor.Path : "생활 목록 다시 조회: " + stale;
            AIPlayerSpikeMod.Log($"{head} LIFE VIEW: {_needReason}");
            return;
        }
        if (stale == null && chosen.kind == "inventory_menu")
        {
            // Even a root entry offered by a prefetch can be explored immediately without revoking the running skill.
            ApplyOrHold(server, player, now, chosen, head);
            return;
        }
        if (stale == null && _reqPrefetch)
        {
            bool stillRunning = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running && AIBody.Current == _prefetchFor;
            if (stillRunning)
            {
                _queued = chosen; _queuedFor = _prefetchFor; _queuedReqStart = _reqStart; _queuedRev = _reqRev; _queuedId = _reqId;
                AIPlayerSpikeMod.Log($"{head} QUEUED (prefetch: starts when '{_prefetchFor.Name}' ends as done)");
                return;
            }
            if (!_prefetchSkillDone) stale = "미리 물은 행동이 정상으로 끝나지 않음";
            else
            {
                _prefetchSkillDone = false;
                PrefetchUsed++;
                Applied++; S.AnsStarted++;
                _needCall = false;
                AIPlayerSpikeMod.Log($"{head} APPLY (prefetch; arrived after '{_prefetchFor?.Name}' ended)");
                Apply(server, player, now, chosen);
                return;
            }
        }
        if (stale != null)
        {
            Discarded++;
            AIPlayerSpikeMod.Log($"{head} DISCARD: {stale}");
            // Combat stage 2 (HEAD review item 1): an answer that is no longer of use (late, already far enough, about a
            // run that ended, target gone) is dropped and asked again with a new observation; it is not an action failure.
            // Until now it was counted into the failure memory and a key discarded twice was left out for 30 s — a stable
            // option ("left 2", "keep away") could vanish only because answers were late. Only real execution failures
            // (the skill's own end: blocked, no item, ...) are remembered (OnSkillEnded).
            if (_reqPrefetch && !_prefetchSkillDone && AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running && AIBody.Current == _prefetchFor)
            {
                PrefetchDropped++;
                return;   // the running action goes on; the normal call follows when it ends
            }
            _prefetchSkillDone = false;
            _needCall = true;
            _needReason = "이전 답 버림(" + stale + ")";
            return;
        }
        ApplyOrHold(server, player, now, chosen, head);
    }

    private static void CallFailed(World server, Entity player, float now, string why, FailKind kind)
    {
        Failed++;
        // combat stage 2 (HEAD review item 5): the wait and the "3 in a row" rule by cause in combat (AIRunGate); out of
        // combat 3 s and the 3-in-a-row stop as before
        bool combat = _inCombat;
        if (AIRunGate.CountsTowardStop(kind, combat)) _consecutiveFails++;
        float wait = AIRunGate.RetryDelay(kind, combat, 0f);   // 2026-11-08: no combat floor (combatMinGapSeconds has no effect)
        _retryAt = now + wait;
        S._failKind = kind; S._blockedFails++;
        if (S._blockedSince < 0f) S._blockedSince = _reqStart;
        _needCall = true;
        _needReason = "재시도(" + why + ")";
        if (combat) AIPlayerSpikeMod.Log($"DECISION #{_reqId} failed ({kind}: {Trim(why, 60)}); in combat: ask again in {wait:F2}s{(AIRunGate.CountsTowardStop(kind, combat) ? $", failures in a row {_consecutiveFails}" : ", not counted toward the 3-in-a-row stop")}; no usable answer since {now - S._blockedSince:F2}s");
        if (_consecutiveFails == 1 || _consecutiveFails % 10 == 0)
            AIPlayerSpikeMod.Reply($"AI: 판단 호출 실패({why}), 선택한 동작과 목표를 유지하며 {wait:F1}초 뒤 다시 시도합니다.", ChatKind.Error, "decisions-fail");
    }

    private static string StaleReason(World server, Entity player, float now, AICandidate c, float age, int rev)
    {
        if (c == null) return "모르는 선택값";
        if (rev != Revision) return $"목표가 바뀜(rev {rev}→{Revision})";
        // Elapsed time alone does not revoke a choice. Recheck its actual target/run below.
        return AIActions.Stale(server, player, c);
    }

    private static void Apply(World server, Entity player, float now, AICandidate c)
    {
        if (c.expeditionNav != null)
        {
            string why = AIExpedition.Navigate(c);
            _needCall = true; _needReason = why ?? "원정 목록 경로 변경";
            if (why == null) _treeStepNext = true;   // the next tree level is asked without the peaceful floor
            return;
        }
        if (c.kind == "travel_turn")
        {
            if (AITravel.TryApplyTurn(server, player, c, out string why)) AIExpedition.Choosing(server, player, c);
            _needCall = why != null; _needReason = why ?? "공간 출구 예약";
            return;
        }
        if (c.kind == "expedition_resume")
        {
            string why = AIActions.Stale(server, player, c);
            if (why != null) { _needCall = true; _needReason = why; return; }
            c = AIExpedition.Resolve(c);
        }
        // Also protects direct callers; normal responses consume this before ApplyOrHold.
        if (c.lifeNav != null)
        {
            string why = AILife.Navigate(c.lifeNav);
            if (why == null) { AIInventoryMenu.Reset("생활 목록 경로 선택으로 이전 가방 메뉴 답 무효화"); _treeStepNext = true; }
            _needCall = true; _needReason = why ?? "생활 목록 경로 변경";
            return;
        }
        string changed = c.life == null && c.inventoryMenu == null ? null : AIActions.Stale(server, player, c);
        if (changed != null) { _needCall = true; _needReason = "실행 전 조건 변경: " + changed; return; }
        if (c.kind == "inventory_menu")
        {
            string stale = AIActions.Stale(server, player, c);
            if (stale == null && AIInventoryMenu.ApplyNavigation(server, player, c, out string menuNote))
            {
                AILife.LeaveNavigation();
                CancelPendingChoices("AI chose inventory menu navigation");
                _needCall = true; _needReason = menuNote; _treeStepNext = true;
                AIPlayerSpikeMod.Log("INVENTORY MENU: " + menuNote + "; current body action and original goal retained");
            }
            else { _needCall = true; _needReason = "가방 메뉴 다시 판단: " + (stale ?? "선택 단계가 바뀜"); }
            return;
        }
        if (c.kind == "stop_action")
        {
            CancelPendingChoices("AI chose action stop");
            AIBody.Stop(server, player, now, "AI가 현재 동작 중단을 선택", true);
            if (_sd && Goal.kind == GoalKind.None) { _sd = false; Revision++; AbortRequest("AI stopped self-defence"); }
            _needCall = true; _needReason = "AI가 동작 중단을 선택";
            return;
        }
        if (c.kind == "finish_goal") { AIGoals.FinishChosen(server, player, now); return; }
        if (c.kind == "request_plan")
        {
            // 3차 실기 (D, 보고 #22~#25 "행동 판단기가 재계획 요청:  /  / "): the request carries the facts, never an empty reason
            string reason;
            try { reason = AIStallText.Replan(AIGoals.Observation, AIExpedition.GoalWaysText(), _blockNote, AIPlanReport.GearLine(server, player), AIExpedition.LastLookText()); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("brain: re-plan facts failed", e); reason = AIStallText.Replan(AIGoals.Observation, "", _blockNote, "", ""); }
            AIPlanner.RequestReplan(server, player, reason);
            _needCall = true; _needReason = "상위 재계획 응답을 기다리는 중";
            return;
        }
        AIExpedition.Choosing(server, player, c);
        AISkill s = AIActions.Make(c);
        if (s != null && c.kind == "explore") s.Tag = "explore:" + c.exploreDirection;
        AIVitals.NoteChoice(Trim(AIContinueText.ForShow(c.desc), 50));
        if (Verbose) AIPlayerSpikeMod.Reply($"AI 판단: {Trim(AIContinueText.ForShow(c.desc), 80)}", ChatKind.Status);
        // 전투 선택지정비 검수 고칠 것 1: the running open-ended action chosen again ("지금 하는 중" or its own key) restarts its limit
        if (AIBody.Current is IRepickable rp && AIBody.Current.Status == SkillStatus.Running && (c.kind == "continue" ? c.key == AIBody.Current.Key : s != null && s.Key == AIBody.Current.Key)) rp.Repicked(now);
        if (s == null) return;
        // v2 §5: choosing the same action and target again continues it instead of restarting it
        if (AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running && !string.IsNullOrEmpty(s.Key) && s.Key == AIBody.Current.Key)
        {
            AIPlayerSpikeMod.Log($"BRAIN: chose the running action again ({s.Key}); continuing it");
            return;
        }
        // recheck N1: the close of the door the closing tail is closing now continues the tail (not a new close from the start)
        if (c.kind == "doorclose" && AIBody.TailRunning && AIEdge.TailContinues(c.key))
        {
            AIPlayerSpikeMod.Log($"BRAIN: chose {c.key} while the closing tail closes that door; continuing the tail");
            return;
        }
        if (_queued != null && _queued != c) DropQueued("다른 행동 시작");
        if (c.inventoryMenu?.IsLeaf == true) AIInventoryMenu.NoteLeafSelected(c);
        _applying = true;
        try { AILife.Starting(c, s); AIExpedition.Starting(server, player, c, s, now); AIBody.StartSkill(server, player, s, now); AISceneLog.NoteSkillFrom(s, c); }
        finally { _applying = false; }
        S._runKey = s.Key ?? ""; S._runProgress = c.progress;
        // combat stage 2: what was chosen against a charging enemy and what its option predicted (prediction vs result)
        if (!string.IsNullOrEmpty(c.pred))
        {
            AIPlayerSpikeMod.Log($"DECISION #{_reqId} PICK {c.key} run #{s.Run} pred={c.pred}{MirrorNote(c)}");
            AIChargeWatch.NotePick(player, _reqId, c.key, c.pred, now);
        }   // its "continue" option later says whether it was a goal step
    }

    // Left/right record (② asks to record, not to change): the mirrored option in the same request and whether its predicted
    // outcome code is the same (tie) or not (the facts tell left from right).
    private static string MirrorNote(AICandidate c)
    {
        string k = c.key ?? "", m = null;
        if (k.Contains("left")) m = k.Replace("left", "#").Replace("right", "left").Replace("#", "right");
        else if (k.Contains("right")) m = k.Replace("right", "left");
        if (m == null) return "";
        var mc = _reqCands?.Find(x => x.key == m);
        if (mc == null) return $" lr=alone({m} not offered)";
        return mc.pred == c.pred ? $" lr=tie({m} pred={mc.pred})" : $" lr=differs({m} pred={mc.pred})";
    }

    // ------------------------------------------------------------------ candidates and input

    private static string _blockNote { get => S._blockNote; set => S._blockNote = value; }

    // The block note and whether it holds a tool-short block, always written together (refactor S2, review F5).
    internal static void SetBlockNote(string note, bool toolShort) { S._blockNote = note; S._blockToolShort = toolShort; }
    internal static string BlockNoteNow => S._blockNote ?? "";   // 3차 실기 (C, D): the "갈 수 없는 대상" facts for the upper LLM

    // refactor S2b: the flag decides; with the test switch, the sentence is compared (TOOLSHORT-MISMATCH)
    private static bool ToolShortRule(string note, bool flag, string where)
    {
        if (AITestSwitches.Test)
        {
            string mm = AIOutcomes.Mismatch("toolshort-" + where, AIOutcomes.ToolShortText(note), flag, $"note='{Trim(note, 120)}'");
            if (mm != null) AIPlayerSpikeMod.Log("TOOLSHORT-MISMATCH " + mm);
        }
        return flag;
    }

    private static bool _inCombat { get => S._inCombat; set => S._inCombat = value; }
    private static World _server { get => BC._server; set => BC._server = value; }

    // Observed (not game-data) estimate of hits and seconds to kill with this weapon, or "unknown".
    private static bool _weaponBroken { get => BC._weaponBroken; set => BC._weaponBroken = value; }   // set by BuildCandidates: the weapon the attack skill will use is broken (durability 0)
    private static string KillEstimate(ObjectID weapon, int enemyHp)
    {
        if (weapon == ObjectID.None) return "처치 시간 모름(무기 없음).";
        if (AIVitals.HitStats(AIVitals.HitKey(weapon, _weaponBroken), out float per, out float sec))
        {
            int hits = (int)math.ceil(enemyHp / math.max(1f, per));
            // 전투-근접결함 F3 / D3: the observed gap is between landed hits (misses and walking up within 2 s in it); the game's
            // swing interval is said apart (melee live run: CopperSword "타격 간격 약 0.9초" while its cooldown is 0.4 s)
            float swingCd = 0f;
            if (_server != null && AIVitals.WeaponData(_server, weapon, out _, out float wcd)) swingCd = wcd;
            return AIWeaponWords.KillEstimate(weapon.ToString(), _weaponBroken, per, sec, swingCd, hits);
        }
        if (_server != null && AIVitals.WeaponData(_server, weapon, out int dmg, out float cd))
        {
            int hits = (int)math.ceil(enemyHp / (float)dmg);
            return $"{weapon} 게임 자료 기본 피해 {dmg}{(cd > 0 ? $", 쿨다운 {cd:F2}초" : "")} → 대략 {hits}타(스킬·방어{(_weaponBroken ? "·부서진 상태" : "")} 반영 안 됨, 실제는 다를 수 있음).";
        }
        return $"처치 시간 모름({weapon} 피해를 아직 못 봄).";
    }

    // AITunnel.Plan for candidate descriptions, cached 1.5 s per target while the AI is within 2 tiles of where it was
    // planned (combat re-decides every ~0.3 s; the skills plan again themselves when they start).
    private const int FrontierTilesPerFrame = 400;
    private static void FrontierJobDone(State st, float now, string how)
    {
        var j = st._fJob; st._fJob = null;
        st._frontier = j.Result; st._frontierAt = now; st._frontierTile = j.Start; st._frontierExpanded = j.Expanded;
        // scene replay S0w (2.5 (나)): the result into its calculation record (the scenes that use it name the record)
        // (no record while recording is off: scenes.off — AIWCalc.Begin gave none, so its result text is not made either)
        if (st._fJobCalc != null)
        {
            try
            {
                var fres = new System.Text.StringBuilder("[");
                for (int fi = 0; fi < j.Result.Count; fi++) { var fr = j.Result[fi]; if (fi > 0) fres.Append(','); fres.Append('[').Append(fr.t.x).Append(',').Append(fr.t.y).Append(','); AISceneJson.Str(fres, fr.dir); fres.Append(',').Append(fr.novelty).Append(',').Append(fr.cost).Append(']'); }
                fres.Append(']');
                AIWCalc.End(st._fJobCalc, now, new[] { new KeyValuePair<string, string>("result", fres.ToString()), new KeyValuePair<string, string>("expanded", j.Expanded.ToString(System.Globalization.CultureInfo.InvariantCulture)) });
                st._frontierCalc = st._fJobCalc;
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("scenes: frontier calc record failed", e); }
        }
        else st._frontierCalc = null;
        st._fJobCalc = null;
        AIPlayerSpikeMod.Log($"BRAIN: frontier search done {how}: expanded {j.Expanded} tiles, {j.Time.ElapsedMilliseconds} ms of work, found {j.Result.Count}");
    }

    // A walk got stuck on a tile the plans counted as open (AIObjects.NoteStuck): cached routes may go through it.
    internal static void ForgetPlans() => S._plans.Clear();
    // 제작대-놓기 검수 E3: one target's cached route (a dig stopped on edge walls a replan found)
    internal static void ForgetPlan(int2 target)
    {
        long k = ((long)target.x << 32) ^ (uint)target.y;
        S._plans.Remove(k); S._plans.Remove(WalkOnlyKey(k));   // 검수 F1: the walk-only plan too
    }

    // detour (검수 H1): with the detour check (plan.alt) — a cached plan made without it does not serve such a call; one
    // made with it serves every call (its first way is the same). The cache's `seen` field holds the flag (1 = checked).
    // Seconds to kill an enemy with this much health (observed weapon stats), -1 if unknown.
    private static float KillSeconds(ObjectID weapon, int enemyHp)
    {
        if (weapon == ObjectID.None || !AIVitals.HitStats(AIVitals.HitKey(weapon, _weaponBroken), out float per, out float sec)) return -1f;
        return (int)math.ceil(enemyHp / math.max(1f, per)) * sec;
    }

    // What a fight with this enemy looks like from this character's own experience: time to kill it (observed damage
    // per hit and hit interval), the damage this kind did to it and how often, hence how many hits and seconds until it
    // would be down at its health now, and how often it went down near this kind. Unknowns are said to be unknown.
    // Facts only; the decision model weighs them (no program rule like "do not attack a strong enemy").
    private static string FightNote(ObjectID weapon, SeenEnemy e, int myHp, int defNow = -1, int maxNow = 0)
    {
        // 전투-동료보호: few observations or a one-hit down from this kind do not give "N번 맞으면 쓰러짐" (AITakenFacts;
        // live run 3 down #1, review G1). 전투-근접결함: the one-hit down inside the words (F3), whole sentences (review fix 6).
        bool has = AIVitals.TakenStats(e.id, out float per, out int n);
        float gap = AIVitals.TakenGap(e.id, out float g) ? g : -1f;
        return KillEstimate(weapon, e.health) + AITakenFacts.FightTail(has, n, per, AIVitals.LethalHit(e.id), myHp, gap, AIVitals.DownsNear(e.id), KillSeconds(weapon, e.health), LethalCtxOf(e.id, defNow, maxNow));
    }

    private static string TakenNote(ObjectID enemy, int defNow = -1, int maxNow = 0)
    {
        int lethal = AIVitals.LethalHit(enemy), downs = AIVitals.DownsNear(enemy);
        string extra = downs > 0 ? $" 이 종류 근처에서 쓰러진 기록 {downs}번." : "";
        bool known = AIVitals.TakenStats(enemy, out float per, out int n);
        return AITakenFacts.Short(known, n, per, lethal, LethalCtxOf(enemy, defNow, maxNow)) + extra;   // 전투-근접결함 F3: the one-hit down is one sentence inside Short
    }
    // 전투-근접결함 re-review 3: the one-hit record's defense / max health and the AI's now
    private static LethalCtx LethalCtxOf(ObjectID enemy, int defNow, int maxNow)
    {
        AIVitals.LethalContext(enemy, out int def, out int max);
        return new LethalCtx(def, max, defNow, maxNow);
    }
    private static readonly Dictionary<string, float> _fullLog = new Dictionary<string, float>();
    // An enemy within 4.5 tiles (keep away is offered) or two within 6 (the multi-enemy line): a close fight.
    // 단계 3: an enemy that cannot come (behind walls / a closed door, judged in this build: AIEdge.ObserveThreat) is not in the close fight
    private static bool CloseFight(AIObservation o) => o.enemies.Exists(x => x.dist <= 4.5f && !AIEdge.LastAssessedCannotCome(x.entity)) || o.enemies.FindAll(x => x.dist <= 6f && !AIEdge.LastAssessedCannotCome(x.entity)).Count >= 2;
    private static bool _closeSet { get => BC._closeSet; set => BC._closeSet = value; }   // the last candidate build used the close-fight set
    private static string _setLog { get => BC._setLog; set => BC._setLog = value; }   // for the SEND log: " set=close-fight", " set=all(close-fight off)" or ""
    private static string _swarmLog { get => BC._swarmLog; set => BC._swarmLog = value; }   // the last input's swarm line, for the SEND log (per call, so not per character state)
    private static string DirName(float2 v) => math.abs(v.x) >= math.abs(v.y) ? (v.x >= 0 ? "동" : "서") : (v.y >= 0 ? "북" : "남");

    // Where a movement option goes relative to the enemies in the fight (within combatRange), so that moves that look
    // alike (keep away, retreat, an explore walk, following someone) can be told apart by the decision model: toward
    // them, away from them, or sideways. Empty when no enemy is in combat range. A fact, not advice.
    // The running movement (keep away, retreat, an explore walk or dig, following) and the tile its next steps go to;
    // set by BuildCandidates. A movement option whose first steps go the same way gets a note: switching would not
    // change where the character goes now, only restart the action (keep away <-> retreat every 0.3-0.7 s at 1-2 tiles
    // from 2-3 enemies, Gemini, ai2 swarm3).
    private static string _curMoveName { get => BC._curMoveName; set => BC._curMoveName = value; }
    private static int2? _curMoveTo { get => BC._curMoveTo; set => BC._curMoveTo = value; }
    private static string SameWay(AIObservation o, int2 target)
    {
        if (!_curMoveTo.HasValue) return "";
        float2 me = o.pos.xz, a = (float2)_curMoveTo.Value - me, b = (float2)target - me;
        if (math.length(a) < 0.5f || math.length(b) < 0.5f) return "";
        return math.dot(math.normalize(a), math.normalize(b)) > 0.7f ? $" 지금 하는 {_curMoveName}과(와) 처음 가는 쪽이 같음({DirName(b)}쪽): 바꿔도 당장 움직이는 쪽은 거의 같고, 지금 행동은 멈추고 이 행동이 처음부터 시작됨." : "";
    }

    private static string Toward(AIObservation o, int2 target)
    {
        string h = Heading(o, (float2)target);
        return h == "" ? "" : h + SameWay(o, target);
    }
    // 전투-근접결함 review 고칠 것 3: the one heading phrase (AIHeading.Toward) for the options and the running walks' text
    internal static string Heading(AIObservation o, float2 target)
    {
        var fight = new List<(float x, float y)>();
        foreach (var e in o.enemies) if (e.dist <= Settings().combatRange) fight.Add((e.pos.x, e.pos.z));
        return AIHeading.Toward(o.pos.x, o.pos.z, target.x, target.y, fight);
    }

    // One line about the fight as a whole when several enemies are close (the per-enemy facts are on the attack options):
    // how many within 3 and 6 tiles, of which kinds and sides, the damage taken in the last 5 s and what that rate means
    // for this health. Facts only.
    private static string SwarmNote(AIObservation o)
    {
        var near = o.enemies.FindAll(x => x.dist <= 6f);
        if (near.Count < 2) return "";
        int c3 = near.FindAll(x => x.dist <= 3f).Count;
        var kinds = new Dictionary<ObjectID, int>(); var sides = new Dictionary<string, int>();
        foreach (var e in near)
        {
            kinds.TryGetValue(e.id, out int k); kinds[e.id] = k + 1;
            string s = DirName(e.pos.xz - o.pos.xz); sides.TryGetValue(s, out int n); sides[s] = n + 1;
        }
        var ks = new List<string>(); foreach (var kv in kinds) ks.Add($"{kv.Key} {kv.Value}");
        var ss = new List<string>(); foreach (var kv in sides) ss.Add($"{kv.Key} {kv.Value}");
        int lost = -AIVitals.HpChange(5f, Time.realtimeSinceStartup);
        string rate = lost > 0 ? $", 최근 5초에 받은 피해 {lost}(초당 약 {lost / 5f:F0}) → 이 속도면 체력 {o.health}이 약 {o.health / math.max(0.1f, lost / 5f):F0}초에 0" : ", 최근 5초에 받은 피해 없음";
        return $"여러 적과 싸우는 중: 6칸 안 적 {near.Count}마리({string.Join(", ", ks)}), 그중 3칸 안 {c3}마리; 방향 {string.Join(", ", ss)}{rate}.";
    }

    private static List<AICandidate> BuildCandidates(World server, Entity player, AIObservation o, bool prefetch, bool breachCall)
    {
        List<AICandidate> result = null;
        var previous = _building;
        if (_building == null) _building = new BuildContext();
        try
        {
            foreach (var step in BuildCandidateSteps(server, player, o, prefetch, breachCall, value => result = value)) { }
            return result;
        }
        finally { _building = previous; }
    }

    // N1 (재실기 2026-11-09): a failed choice build (any exception but a changed preparation) is counted; a finished
    // preparation ends the run. The rule is AIBuildFallback (Core): from MinimalAfter in a row the next build is the
    // minimal set, at ReportAfter the upper LLM gets an event and the host a chat line (once per run).
    private static void BuildFailed(Exception e, float now)
    {
        var s = S;
        s._buildFails++;
        s._buildFailWhy = AIBuildFallback.Short(e.GetType().Name, AIBuildFallback.FirstModFrame(e.StackTrace));
        AIPlayerSpikeMod.Log($"BRAIN: choice build failed {s._buildFails} in a row ({s._buildFailWhy}){(AIBuildFallback.Minimal(s._buildFails, s._buildMinimalLast) ? "; the next build is the minimal set" : "")}");
        if (!AIBuildFallback.Report(s._buildFails)) return;
        string ev = AIBuildFallback.Event(s._buildFails, s._buildFailWhy);
        try { AIPlanner.AddEvent(ev, true); } catch (Exception x) { AIPlayerSpikeMod.LogError("brain: build-failure event failed", x); }
        AIPlayerSpikeMod.Reply("AI " + ev, ChatKind.Error);
    }
    private static void BuildFinished()
    {
        var s = S;
        if (s._buildMinimalLast) return;   // a minimal set went out; the full build is tried next and decides
        if (s._buildFails > 0) AIPlayerSpikeMod.Log($"BRAIN: choice build finished after {s._buildFails} failed in a row ({s._buildFailWhy})");
        s._buildFails = 0; s._buildFailWhy = "";
    }

    // N1: the minimal set after failed builds — the running action's "continue", the open bag menu's own entries (when they
    // can be read), wait with the fact, and stop / request_plan. Each part on its own; a prefetch gets nothing (decided later).
    private static List<AICandidate> MinimalCandidates(World server, Entity player, AIObservation o, bool prefetch)
    {
        var list = new List<AICandidate>();
        if (prefetch) return list;
        // scene replay S0b pilot: the running action, the wait setting and the failed-build facts through the build's window
        var w = Window(server, player, prefetch);
        if (w.B(AIWorldKeys.Common.SkillOn))
        {
            string ckey = w.S(AIWorldKeys.Common.SkillKey);
            list.Add(new AICandidate { kind = "continue", key = ckey, run = w.I(AIWorldKeys.Common.SkillRun), progress = w.S(AIWorldKeys.Common.RunKey) != ckey || w.B(AIWorldKeys.Common.RunProgress), desc = $"계속하기 — 지금 하는 '{w.S(AIWorldKeys.Common.SkillName)}'({ckey}) 이어 하기." });
        }
        w.RecordCall(AIGen.CommonMinContinue, list, 0);
        try { list = ListOpenHolds(server, player, InventoryChoiceSurface(server, player, o, list)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: minimal set: menu entries failed", e); }
        int waitAt = list.Count;
        list.Add(new AICandidate { kind = "wait", key = "wait", desc = $"기다리기 — {w.F(AIWorldKeys.Common.WaitSeconds):F0}초 제자리에 서 있기. {AIBuildFallback.Fact(w.I(AIWorldKeys.Common.BuildFails), w.S(AIWorldKeys.Common.BuildFailWhy))}" });
        w.RecordCall(AIGen.CommonMinWait, list, waitAt);
        AddCommonControls(list, prefetch, w);
        for (int i = 0; i < list.Count; i++) list[i].value = AIRequestText.Value(i);
        AIPlayerSpikeMod.Log($"BRAIN: minimal choice set after {S._buildFails} failed builds in a row: {list.Count} choices");
        return list;
    }

    // One judgment of "an open choice view" (bag/life/expedition menu). 상자 트리 재설계 (2026-11-10): no chest open mode.
    private static bool ChoiceViewOpen => AIInventoryMenu.Active || AILife.Cursor.Open || AIExpedition.Active;
    // A build called again from inside a full build (the tool-short rebuild; 전투 판단지연 ① 검수 F1: the untrimmed rebuild of a
    // trimmed combat build) is part of it: never the minimal set, and its finish clears the failure count (AIBuildFallback S3)
    private static bool InnerRebuild => _rebuildingForTool || S._cmTrimOff;
    private static IEnumerable<int> BuildCandidateSteps(World server, Entity player, AIObservation o, bool prefetch, bool breachCall, Action<List<AICandidate>> complete)
    {
        S._cmTrimmed = false;   // 전투 판단지연 ①: set by this build's mode reading (CandBuild.CombatModeNow)
        // N1: after failed builds in a row the minimal set goes out instead (AIBuildFallback), so a decision still can
        // S3: the tool-short rebuild (_rebuildingForTool, a call from inside the full build) never turns into the minimal set
        if (AITestSwitches.MinSet && !InnerRebuild) { complete(MinimalCandidates(server, player, o, prefetch)); yield break; }   // TEST ONLY minset.on (scene replay S0 review M2)
        if (AIBuildFallback.MinimalNow(S._buildFails, S._buildMinimalLast, InnerRebuild)) { S._buildMinimalLast = true; complete(MinimalCandidates(server, player, o, prefetch)); yield break; }
        S._buildMinimalLast = false;

        var b = PrepareCandidateBuild(server, player, o, prefetch, breachCall);
        yield return R2Split;   // 모드성능2 R2: Prep() was one block (cand.prep, live-4 start:observe>cands:sync2): its four parts in the old order
        using (AIFrameProf.S("cand.prep.goal")) b.PrepGoal();   // 모드성능2 R2
        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.prep.edge")) b.PrepEdge();   // 모드성능2 R2
        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.prep.hold")) b.PrepHold();   // 모드성능2 R2
        List<AICandidate> candidates = null;
        foreach (var step in CollectCandidateSteps(b, result => candidates = result)) yield return step;
        AIFrameProf.Phase = "cands:after";
        // 사실 수정 2026-11-09 (재실기 #44 등 60판: 채집·이동 목록 펼치기 둘, 45판: "(주요 목표 … 나옴)" 두 번): the tool-short rebuild
        // ran the whole build inside and handed its finished choices here; composing and refining them again doubled them
        if (b.Rebuilt) { complete(candidates); yield break; }

        using (AIFrameProf.S("cand.compose.view")) AITravel.ObserveView(server, player);   // 모드성능2 R2: Compose's first call, ahead (at most every 0.5 s: Compose's own call then returns at once)
        yield return R2Split;   // 모드성능2 R2: the view scan (and its 10 s save) | the area analysis, the verdicts and the exit choices (one piece: one map)
        using (AIFrameProf.S("cand.compose.travel")) AITravel.Compose(server, player, o, candidates);   // 모드성능2 R2: ComposeCandidateMenus' first line, moved here unchanged
        yield return R2Split;   // 모드성능2 R2: the travel compose | the rest of compose and the filter (both read the open menus: one piece)
        using (AIFrameProf.S("cand.compose")) candidates = ComposeCandidateMenus(server, player, o, b, candidates);   // 모드성능2 R0: compose / filter / finish apart
        // 가방상자 실기3 결함 7: the preparation was reused for an open bag menu that is closed now (a goal change closed it while
        // the build ran): build again in full, so the closed menu's choices never stand on a stale preparation
        if (MenuPrep.RebuildAfter(b.PrepReused, AIInventoryMenu.Active))
        {
            AIPlayerSpikeMod.Log("BRAIN: the bag menu closed during a build that reused the last preparation; building again in full");
            Window(server, player, prefetch).Rebuilds++;   // scene hdr rebuilds: the same preparation window
            foreach (var step in BuildCandidateSteps(server, player, o, prefetch, breachCall, complete)) yield return step;
            yield break;
        }

        candidates = FilterCandidateChoices(server, player, o, b, candidates, out bool trimWaitLeft);
        // 전투 판단지연 ①: a trimmed build whose combat surface came out empty or failed (CombatMenu's fallback to the whole set), whose
        // mode ended while it was built (a kept preparation, AIPrepRestart), or that kept a "wait" a full build may drop (검수 F2),
        // would send another set than the full build: build again untrimmed, as a build without the trim would have done
        if (b.Trimmed && (b.MenuEmpty || !S._cmOn || trimWaitLeft))
        {
            AIPlayerSpikeMod.Log($"COMBAT TRIM: {(!S._cmOn ? "the combat mode ended during the trimmed build" : b.MenuEmpty ? "no combat choice in the trimmed build" : "a goal's 'wait' left in the trimmed build")}; building again untrimmed (the full set goes out)");
            S._cmTrimOff = true;
            Window(server, player, prefetch).Rebuilds++;   // scene hdr rebuilds: the same preparation (same pinned window)
            try { foreach (var step in BuildCandidateSteps(server, player, o, prefetch, breachCall, complete)) yield return step; } finally { S._cmTrimOff = false; }
            yield break;
        }

        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.finish")) FinishCandidateChoices(o, b, candidates);
        complete(candidates);
    }

    // 모드성능2 R2 검수 M1: what the pieces of one old step must read alike (AIBrain.Preparation.cs compares it across a split point): the combat
    // 모드성능2 R2: mode and the fight (combatPrep, reusePrep, the trim, CombatOnly, the input), the open lists (bag / life / expedition: the
    // 모드성능2 R2: compose surfaces, TreeOnly, the input), the test hold and each script area in charge (JudgeExits, KeepGoalDirect, StepScriptDecides)
    private static long R2Sig(Preparation job)   // 모드성능2 R2
    {   // 모드성능2 R2
        long sig = (S._cmOn ? 1L : 0) | (S._inCombat ? 2L : 0) | (AIInventoryMenu.Active ? 4L : 0) | (AILife.Cursor.Open ? 8L : 0) | (AIExpedition.Active ? 16L : 0) | (AITestControl.Held ? 32L : 0);   // 모드성능2 R2
        for (int i = 0; i < _stepAreas.Length; i++) if (_stepAreas[i].On() && _stepAreas[i].InCharge != null && _stepAreas[i].InCharge()) sig |= 64L << i;   // 모드성능2 R2
        return sig;   // 모드성능2 R2
    }   // 모드성능2 R2
    private static CandBuild PrepareCandidateBuild(World server, Entity player, AIObservation o, bool prefetch, bool breachCall)
    {
        NoProgressBegin(server, player);   // 반복오류 2026-11-11: this build's no-progress verdict (order, marks, the dig-out way)
        AILife.ObserveContext(server, player);
        // 가방상자 실기3 결함 7: a decision build inside the bag menu reuses the last full preparation of the goal (MenuPrep): its
        // chest needs stay for the menu's steps (the preparation that would note them again is not run)
        bool reusePrep = MenuPrep.Reuse(AIInventoryMenu.Active, prefetch, S._prepGoalRev == AIGoals.GoalRevision, AICombatMode.SkipNonCombatPrep(S._cmOn, prefetch));
        if (!reusePrep) AIBase.BeginNeeds();   // 검수 1 F5: this build's chest needs start empty
        AIInventory.AreaRepWalks.Clear();
        // 상자 트리 재설계 (사용자 결정 2026-11-10): the chest open mode is gone — a chest errand opens and closes its chest itself
        // 3-지연.md: the parts before the first yield run in one preparation step; each is a frame-profiler section, and
        // AIFrameProf.Phase names the step group a slow step belongs to
        AIFrameProf.Phase = "cands:sync";
        CandBuild b;
        // 6-끊김수정.md: a yield between these sections (each 3-25 ms in the retest2 run; together one 40-75 ms step) lets
        // the scheduler's frame budget split them; the observation, the build and its batch are the same across them
        using (AIFrameProf.S("cand.new")) b = new CandBuild(server, player, o, prefetch, breachCall) { ReusePrep = reusePrep };
        using (AIFrameProf.S("cand.handweapon")) b.HandWeaponFirst();   // 재확인 4 R8: the hand weapon before any attack fact of this build
        using (AIFrameProf.S("cand.prep")) b.Prep();
        return b;
    }

    private static IEnumerable<int> CollectCandidateSteps(CandBuild b, Action<List<AICandidate>> complete)
    {
        AIFrameProf.Phase = "cands:sync2"; yield return 1;
        using (AIFrameProf.S("cand.continue")) b.Continue();
        yield return R2Split;   // 모드성능2 R2: live-4 cands:sync2>cands:sync3 (the running action | the enemies, each enemy its own piece)
        foreach (var step in TimedSteps(b.EnemiesSteps(), "cand.enemies")) yield return step;   // 모드성능 S2: its route asks measured ahead in steps
        AIFrameProf.Phase = "cands:sync3"; yield return 1;
        foreach (var step in TimedSteps(b.CombatRetreatAhead(), "cand.combat")) yield return step;   // 모드성능 S2: the retreat option's route, ahead
        yield return R2Split;   // 모드성능2 R2: live-4 cands:sync3>cands:walls (the combat options with the mode reading | the brute | the food)
        using (AIFrameProf.S("cand.combat")) b.CombatOptions();
        using (AIFrameProf.S("cand.combatmode")) b.CombatModeNow();   // 전투 선택지정비: this build's threat reading goes through the combat mode
        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.brute")) b.Brute();
        yield return R2Split;   // 모드성능2 R2
        using (AIFrameProf.S("cand.food")) b.Food();
        if (!AIInventoryMenu.Active)
        {
            // 전투 판단지연 ① (AICombatMode.TrimForCombat): a trimmed combat build leaves out the field targets the combat surface
            // drops (visible ores to dig, breakables, remembered ores, remembered frontiers) and builds the visible walls / roots
            // only for the goal-target ranking of a goal item in view (KeepsGoalTargets); items, follow and help stay (the goal
            // walk, the help attack) with their non-combat route searches left out inside
            AIFrameProf.Phase = "cands:walls"; yield return 1;
            if (b.KeepsGoalTargets) using (AIFrameProf.S("cand.walls")) b.Walls();
            AIFrameProf.Phase = "cands:digore";
            if (!b.Trimmed) foreach (var step in b.DigOreSteps()) yield return step;
            AIFrameProf.Phase = "cands:breakables";
            if (!b.Trimmed) foreach (var step in b.BreakablesSteps()) yield return step;
            if (b.KeepsGoalTargets) using (AIFrameProf.S("cand.roots")) b.Roots();
            AIFrameProf.Phase = "cands:memores";
            if (!b.Trimmed) foreach (var step in b.RememberedOresSteps()) yield return step;
            AIFrameProf.Phase = "cands:items";
            foreach (var step in b.ItemsSteps()) yield return step;
            AIFrameProf.Phase = "cands:follow";
            foreach (var step in b.FollowSteps()) yield return step;
            using (AIFrameProf.S("cand.help")) b.Help();
            yield return R2Split;   // 모드성능2 R2: live-4 cands:follow>cands:explore (the help | the exploration's first part)
            AIFrameProf.Phase = "cands:explore";
            if (!b.Trimmed) foreach (var step in b.ExploreSteps()) yield return step;
        }
        else b.FieldSkipped();   // N1: what only the skipped steps set (gather facts, the follow way's blocked cells)
        AIFrameProf.Phase = "cands:routes";
        foreach (var step in b.PreparePublishedRoutes()) yield return step;
        AIFrameProf.Phase = "cands:assemble";
        foreach (var step in b.AssembleSteps(complete)) yield return step;
    }

    private static List<AICandidate> ComposeCandidateMenus(World server, Entity player, AIObservation o, CandBuild b, List<AICandidate> candidates)
    {
        // 전투 판단지연 ① (검수 S6): gather groups are dropped in combat and never ranked among the goal targets (AIExpedition.Compose);
        // the item they would set on a wall / root is the one PreparePublishedRoutes set already (AIGathering.ProductOf)
        if (!b.Trimmed) AIGathering.AddCandidates(server, player, o, candidates);
        MarkPathBlockers(candidates);   // D16: the cells blocking the goal's failed way (kept and said)
        // re-review f: this character's unfilled secondary goals, so their visible targets stay direct like the main goal's
        AIExpedition.ExtraGoalItems.Clear();
        try { foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled) AIExpedition.ExtraGoalItems.Add(x.Item); } catch (Exception e) { AIPlayerSpikeMod.LogError("brain: extra goals failed", e); }
        // (검수 1-1: only while the script decides — never in the combat mode or a trimmed combat build, whose choices stay the base's)
        AIExpedition.KeepGoalDirect = StepScriptKeepGoalDirect() && !b.Trimmed;   // 채집 스크립트: the goal's targets all stay direct (read by this Compose call only)
        try { using (AIFrameProf.S("cand.compose.exped")) candidates = AIExpedition.Compose(server, player, o, candidates, _building?.Query, AIBody.Current is TravelSkill run && run.Moving, b.Trimmed); }
        finally { AIExpedition.KeepGoalDirect = false; }
        candidates = InventoryChoiceSurface(server, player, o, candidates);
        if (AITestSwitches.CraftScript && CraftScriptInCharge && !b.Trimmed) CraftScriptLoad(server, player, o, candidates);   // 실행층 정비 ① (design 2-6): the rows the ① rules load, after the bag surface
        return candidates;
    }

    private static List<AICandidate> FilterCandidateChoices(World server, Entity player, AIObservation o, CandBuild b, List<AICandidate> candidates, out bool trimWaitLeft)
    {
        using var section = AIFrameProf.S("cand.filter");   // 모드성능2 R0
        candidates = ListOpenHolds(server, player, candidates);   // F1: a held list "open" stays when it is the goal's way
        // review 고칠 것-3 (2026-11-08): a prefetch ("what after the running action") gets the same goal refinement
        candidates = RefineForGoal(server, player, candidates);
        candidates = InstantDoneHold(server, player, candidates);   // 반복오류 C: a walk that just ended at once here is not offered again from this spot
        // 반복오류 B: under a store / bag goal its way through the lists comes before any gathering still offered
        if (AIFieldChoices.ListGoal(Goal.kind))
            AIFieldChoices.WayBeforeGather(candidates, c => c.kind == "inventory_menu" || c.kind == "life_nav" && c.listFitsGoal || c.progress && (c.kind == "store" || c.kind == "take" || c.kind == "inventory"),
                c => Array.IndexOf(AIFieldChoices.GatherKinds, c.kind ?? "") >= 0);
        // 전투 판단지연 ① 검수 F2: with a goal (not follow) the refinement leaves "wait" only when no body work is offered; the
        // trimmed build has none of the field targets a full build would count, so a "wait" left here may be one the full build
        // drops. Remember that before filtering the visible tree and combat options.
        trimWaitLeft = b.Trimmed && AICombatMode.TrimWaitUnsure(Goal.kind != GoalKind.None, Goal.kind == GoalKind.Follow, candidates.Exists(c => c.kind == "wait"));
        candidates = TreeOnly(o, candidates);   // tree-only 2026-11-08: an open tree offers its own entries (+ survival)
        // 실기 D7: options into the upper LLM's avoid zones. After TreeOnly (검수 작은 것 5): "another way outside the zones"
        // counts only the options actually offered, so an open list whose leaves are all inside keeps them with the fact
        candidates = AvoidZones(candidates);
        using (AIFrameProf.S("cand.combatonly")) candidates = CombatOnly(server, player, o, b, candidates);   // 전투 선택지정비: in the combat mode only the combat choices
        using (AIFrameProf.S("cand.postexit")) candidates = PostExitFacts(server, player, o, candidates, b);   // 전투-근접결함 F7: after a combat mode, the foes of it
        return candidates;
    }

    private static void FinishCandidateChoices(AIObservation o, CandBuild b, List<AICandidate> candidates)
    {
        // D15: a waiting corridor run's exits come right after the combat options and "continue"
        // 가방상자 실기5 검수 B-1: the goal chest's direct errand first (the last word on its place), then the exits behind it
        AIFieldChoices.LeadAfterCombat(candidates, AIInventoryMenu.IsGoalChestDirect, c => AIFieldChoices.IsCombat(c.kind, c.key) || c.combatHeal);
        AIFieldChoices.ExitsFirst(candidates, c => AIFieldChoices.IsExitChoice(c.kind, c.key), c => AIFieldChoices.IsCombat(c.kind, c.key) || c.combatHeal || c.kind == "continue" || AIInventoryMenu.IsGoalChestDirect(c));
        ExploreArrange(candidates, b.JudgeWalk);   // 탐험 지도 판정: new exits → dig choices of the map verdict → known exits, the whole-map sentence
        // 반복오류 2026-11-11: a stalled window sends the repeated choices to the end with the fact and, for an exploration /
        // movement goal, brings the dig-out way to the front (order and marks only)
        NoProgressSurface(candidates);
        AIExpedition.ChoicesSent(candidates);   // D17: the compact field report refers to the choices actually offered
        ChoiceTails(o, candidates, b.Aware, b.HeldAny);   // FINAL2 (after ChoicesSent: the list's contents are those outside the sent choices)
        _exploreOptions = candidates.FindAll(c => c.kind == "explore" || c.kind == "dig" && c.progress && Goal.kind == GoalKind.Explore).Count;
        for (int i = 0; i < candidates.Count; i++) candidates[i].value = AIRequestText.Value(i);
    }

    // FINAL2 (선택지 문구 재전송 2026-11-09, AIChoiceTails): the facts the replay showed the model needs where it reads the
    // option — health and the nearest / noticing enemies on eating, retreat and keep-away, health on attack-type options,
    // what the gather/move list holds on its open / gather branch — and the eat option's running effect last. Each
    // candidate's factTail is used once (the tool-short rebuild hands finished choices back without a second pass).
    private static void ChoiceTails(AIObservation o, List<AICandidate> candidates, List<(string id, float dist)> aware, bool held)
    {
        try
        {
            string hp = AIChoiceTails.Health(o.health, o.maxHealth);
            string near = o.enemies.Count > 0 ? AIChoiceTails.NearEnemy(o.enemies[0].id.ToString(), o.enemies[0].dist) : "";
            string threat = AIChoiceTails.Threat(aware, held);
            string peek = null;
            foreach (var c in candidates)
            {
                if (c.kind == "eat")
                {
                    if (AIChoiceTails.Heals(c.desc)) c.desc += hp;   // F_eatHp
                    c.desc += near;                                   // F_eatRisk
                }
                else if (AIChoiceTails.FightKind(c.kind, c.key)) c.desc += hp;   // F_hpFight
                if (AIChoiceTails.ThreatKind(c.kind)) c.desc += threat;          // F_threat
                if (AIChoiceTails.ListPeekTarget(c.kind, c.desc))                // F_listPeek
                {
                    if (peek == null) { string gi = AIChoiceTails.ListGoalItem(Goal.Text, Goal.kind == GoalKind.Gather); peek = AIChoiceTails.ListPeek(AIExpedition.InsideCounts(), gi, AIExpedition.TravelGoalWays(gi)); }
                    c.desc += peek;
                }
                if (!string.IsNullOrEmpty(c.factTail)) { c.desc += c.factTail; c.factTail = ""; }
            }
        }
        catch (Exception e)
        {
            AIPlayerSpikeMod.LogError("brain: choice tails failed", e);
            foreach (var c in candidates) if (!string.IsNullOrEmpty(c.factTail)) { c.desc += c.factTail; c.factTail = ""; }
        }
    }

    // 2026-11-08 목표 계층 2단계 (AIFieldChoices): with a goal, gathering that gives neither the step's items nor an unfilled
    // secondary goal (nor food while hungry with none in the bag), "wait" and the menus a goal never uses are left out;
    // the kept gathering says which goal it serves. The rule is Core (core-tests FC); this maps the candidates to it.
    // Tree-only (2026-11-08 user decision; AIFieldChoices.TreeOnly): with the gather/move list open, the life list open or
    // the bag menu active, only that tree's entries stay (nav entries and leaves: AIExpedition marks its leaves treeEntry,
    // life leaves carry c.life, bag entries are inventory_menu / c.inventory), plus the combat options in combat and
    // eating in the hunger danger band. The running body action goes on (no option stops it). 검수 F2: a healing eat of the
    // combat options goes to the rule as kind "heal" (a combat survival option in combat, not only a hunger eat).
    private static List<AICandidate> TreeOnly(AIObservation o, List<AICandidate> candidates)
    {
        try
        {
            bool exp = AIExpedition.Active, life = AILife.Cursor.Open, bag = AIInventoryMenu.Active;
            if (!exp && !life && !bag) return candidates;
            var rows = new List<(string kind, string key, string tree)>(candidates.Count);
            foreach (var c in candidates)
            {
                string tree = c.kind == "expedition_nav" || c.treeEntry ? "exp" : c.kind == "life_nav" || c.life != null ? "life"
                    : c.kind == "inventory_menu" || c.inventory != null ? "bag" : "";
                rows.Add((c.combatHeal && c.kind == "eat" ? AIFieldChoices.HealKind : c.kind ?? "", c.key ?? "", tree));
            }
            string removed = AIFieldChoices.TreeOnly(rows, exp, life, bag, _inCombat, o.hunger, out bool[] keep);
            var kept = new List<AICandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++) if (keep[i]) kept.Add(candidates[i]);
            if (removed != "") AIPlayerSpikeMod.Log($"BRAIN: tree open ({(exp ? "gather/move list " : "")}{(life ? "life list " : "")}{(bag ? "bag menu" : "")}) left out: {removed}");
            return kept.Count > 0 ? kept : candidates;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: tree-only refinement failed", e); return candidates; }
    }

    // 실기 D7 (2026-11-09 user decision; Core/AIAvoidZones): a move / goal option whose destination is inside a zone the
    // upper LLM set ("avoid") is left out while another way remains; else it stays and says the zone's why. Combat options
    // and the rest are not judged (AIAvoidRules.Judged).
    private static List<AICandidate> AvoidZones(List<AICandidate> candidates)
    {
        try
        {
            var zones = AIPlanner.AvoidZonesNow();
            if (zones.Count == 0) return candidates;
            var rows = new List<AvoidRow>(candidates.Count);
            foreach (var c in candidates)
                rows.Add(new AvoidRow { kind = c.kind ?? "", label = c.targetLabel ?? "", hasTile = true, x = c.tile.x, y = c.tile.y, progress = c.progress });
            string log = AIAvoidRules.Apply(rows, zones);
            if (log == "") return candidates;
            var kept = new List<AICandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++)
            {
                if (rows[i].removed) continue;
                if (rows[i].note != "") candidates[i].desc += rows[i].note;
                kept.Add(candidates[i]);
            }
            AIPlayerSpikeMod.Log($"BRAIN: {log}");
            return kept;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: avoid-zone refinement failed", e); return candidates; }
    }

    // F1 (독립 검수 2026-11-09, 재실기 #506-#536): the lists' held "open" entries (N3 look memory) against the whole offered
    // set. Under "기지 상자에 CopperBar 보관" the life list and the bag menu were the only ways to the goal; both held left
    // eating and exploring. A held entry stays (with its "최근 N초 전에 펼쳐 봄 … 고른 것 없이 닫음" note) when its list holds
    // a way that fits the goal (life: the goal's branch; bag: a bag goal and its item; gather/move: visible goal targets
    // only in the list) or when no other offered choice moves the goal (progress); without a goal the hold applies.
    private static List<AICandidate> ListOpenHolds(World server, Entity player, List<AICandidate> candidates)
    {
        try
        {
            if (!candidates.Exists(c => c.heldOpen)) { S._listHoldLogged = ""; return candidates; }
            var rows = new List<(bool held, bool fitsGoal, bool progress, string name)>(candidates.Count);
            bool expFit = false;
            // 3차 실기 (B, t1415-1479): the gather/move list fits the goal only while it holds a goal target that may still be
            // offered (known dead ends left out) and the last look did not show that way and leave it unchosen
            if (Goal.IsReal && candidates.Exists(c => c.heldOpen && c.kind == "expedition_nav")) expFit = AIExpedition.GoalWayInList && !AIExpedition.GoalLookedAndLeft;
            foreach (var c in candidates)
            {
                bool fits = c.kind == "expedition_nav" ? expFit : c.listFitsGoal;
                string name = c.kind == "life_nav" ? "생활 목록" : c.kind == "inventory_menu" ? "가방 메뉴" : c.kind == "expedition_nav" ? "채집·이동 목록" : c.kind;
                rows.Add((c.heldOpen, fits, c.progress, name));
            }
            string log = ListBrowseMemory.Apply(rows, Goal.IsReal, out bool[] keep);
            if (AIInputTrim.LogChanged(ref S._listHoldLogged, log)) AIPlayerSpikeMod.Log($"BRAIN: list open after a look closed without a choice ({Goal.kind}): {log}");
            var kept = new List<AICandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++) if (keep[i]) kept.Add(candidates[i]);
            return kept;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: list hold failed", e); return candidates; }
    }

    // The goal as the field refinement sees it (RefineForGoal; F1 uses its visible goal targets inside the gather/move list).
    private static FieldGoal FieldGoalNow(World server, Entity player)
    {
        // 반복오류 B: the step's item counts for the gathering rule only when having it completes the step (AIFieldChoices.GoalItemGathered)
        var g = new FieldGoal { kind = Goal.kind, item = Goal.IsReal && Goal.item != ObjectID.None ? AIFieldChoices.GoalItemFor(Goal.kind, Goal.item.ToString()) : "",
            foodNeed = S._foodNeedNow, lifeOpen = AILife.Cursor.Open, bagMenuActive = AIInventoryMenu.Active };
        foreach (var w in S._wantedNow) g.wanted.Add(w.ToString());
        foreach (var kv in S._prepForNow) g.prepFor[kv.Key.ToString()] = kv.Value.ToString();   // 선택지 사실 결함 ⑨
        foreach (var x in AIPlanner.ExtraGoalsNow(server, player)) if (!x.Filled) g.extra.Add((x.Item, x.Have, x.Count));
        foreach (var h in AIExpedition.HiddenVisibleItems) g.hiddenVisible.Add(h);   // review 고칠 것-1
        return g;
    }

    private static List<AICandidate> RefineForGoal(World server, Entity player, List<AICandidate> candidates)
    {
        try
        {
            var g = FieldGoalNow(server, player);
            try { g.bagFull = !AIBody.BagHasRoomFor(server, player, Goal.IsReal ? Goal.item : ObjectID.None); } catch { }   // review 작은 것 5
            var fl = new List<FieldChoice>(candidates.Count);
            foreach (var c in candidates)
            {
                // review 막음-2: products from what the builder knows (gives), then group resources, then the item / product
                bool remembered = (c.targetLabel ?? "").StartsWith(AIFieldChoices.RememberedOreLabel);
                bool visibleGoalWalk = c.kind == "dig" && (c.targetLabel ?? "").StartsWith("보이는 채집 대상 ");
                List<string> gives = c.gives?.ConvertAll(x => x.ToString());
                List<string> res = null;
                if (c.resources != null && c.resources.Length > 0)
                {
                    res = new List<string>();
                    foreach (var r in c.resources) { string it = r.Split('@')[0]; if (AIGoals.TryItemPublic(it, out ObjectID rid, out _) && !res.Contains(rid.ToString())) res.Add(rid.ToString()); }
                }
                string single = "";
                if ((gives == null || gives.Count == 0) && (res == null || res.Count == 0) && (Array.IndexOf(AIFieldChoices.GatherKinds, c.kind ?? "") >= 0 || remembered))
                {
                    ObjectID id = c.itemId;
                    if (id == ObjectID.None && c.kind != "dig") { try { id = AIGathering.ProductOf(server, c); } catch { } }
                    single = id == ObjectID.None ? "" : id.ToString();
                }
                fl.Add(AIFieldChoices.Describe(c.kind, c.key, c.desc, remembered, visibleGoalWalk, gives, res, single, c.progress, c.hungerFood,
                    p => { try { return AIGoals.TryItemPublic(p, out ObjectID pid, out _) && AIFood.HungerAdd(server, pid, 0) > 0; } catch { return false; } }));
                fl[fl.Count - 1].blocker = c.pathBlocker;   // D16
            }
            if (AITestSwitches.GatherHand) GatherHandOffMark(server, player, candidates, fl);   // 채집결함고침 2 (실기 15 Q2): the off-goal ore rows Compose kept direct for Q2 are not left out here
            string removed = AIFieldChoices.Refine(fl, g);
            var kept = new List<AICandidate>(candidates.Count);
            for (int i = 0; i < candidates.Count; i++) if (!fl[i].removed) { candidates[i].desc = fl[i].desc; kept.Add(candidates[i]); }
            if (removed != "") AIPlayerSpikeMod.Log($"BRAIN: goal choices ({Goal.kind} {g.item}) left out: {removed}");
            return kept;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: goal choice refinement failed", e); return candidates; }
    }

    // This is the public choice surface. Existing base/craft/farm skills keep their internal preparation work, while
    // ordinary per-item inventory leaves use the inventory tree. Fully specified life-bound storage is a
    // separately approved direct consumer, and an open life view owns its own lossless navigation.
    private static List<AICandidate> InventoryChoiceSurface(World server, Entity player, AIObservation observation, List<AICandidate> ordinary)
    {
        using var section = AIFrameProf.S("cand.compose.inv");   // 모드성능2 R0
        if (AILife.BlocksInventoryView(server, player)) return ordinary;
        // 전투 판단지연 ①: a trimmed combat build (the bag menu closed) — the menu entries and the bag kinds this removes are all
        // dropped by the combat surface
        if (S._cmTrimmed && !AIInventoryMenu.Active) return ordinary;
        AIBase.SealNeeds();   // 상자 트리: what this build's features wanted from chests is said on the bag tree's steps
        var menu = AIInventoryMenu.Candidates(server, player, observation, AIBody.Current?.Key ?? "");
        bool active = AIInventoryMenu.Active;
        bool danger = observation.enemies.Exists(e => e.dist <= Settings().combatRange && !AIEdge.LastAssessedCannotCome(e.entity));
        ordinary.RemoveAll(c => c.kind == "inventory_menu" || c.life == null && (c.kind == "inventory" || c.kind == "store" || c.kind == "take") || active && !InventoryMenuControl(c, danger, observation.enemies.Exists(e => e.entity == c.entity)));
        // 가방상자 실기5 검수 작은 것 5: the goal chest's direct errand takes the recent-failure rule too (it is added behind
        // AICandidateAssembler.Mark): noted after a failure, left out after LeaveOutAfter same-reason failures in the window
        for (int i = menu.Count - 1; i >= 0; i--)
        {
            if (!AIInventoryMenu.IsGoalChestDirect(menu[i])) continue;
            string failNote = AICandidateAssembler.FailNote(_fails, menu[i].key, Time.realtimeSinceStartup, FailMemorySeconds, out bool leaveOut);
            if (leaveOut) { AIPlayerSpikeMod.Log($"INVENTORY MENU: goal chest direct errand left out —{failNote}"); menu.RemoveAt(i); }
            else menu[i].desc += failNote;
        }
        ordinary.AddRange(menu);
        // 가방상자 실기5 고칠 것 4: the goal chest's direct errand (a store / take goal naming its chest) leads the choices (검수 B-1:
        // after the combat options)
        AIFieldChoices.LeadAfterCombat(ordinary, AIInventoryMenu.IsGoalChestDirect, c => AIFieldChoices.IsCombat(c.kind, c.key) || c.combatHeal);
        for (int i = 0; i < ordinary.Count; i++) ordinary[i].value = AIRequestText.Value(i);
        return ordinary;
    }
    private static bool InventoryMenuControl(AICandidate candidate, bool danger, bool enemyTarget)
    {
        switch (candidate.kind)
        {
            case "continue": case "stop_action": case "finish_goal": case "request_plan": case "eat": return true;
            case "dig": return danger && enemyTarget; // the existing route to a threatening enemy, not another goal's dig
            case "attack": case "attacknow": case "away": case "retreat":
            case "hit": case "approach": case "hold": case "step": case "combo": case "doorclose": return danger;
            default: return false;
        }
    }

    // ---- refactor S6a: assembly recorder (test switch decisionlog.on only). What the final assembly of BuildCandidates
    // (regroup, set choice, body filter, failure marks, limit, wait, values) gets and gives, written to the decision log as
    // ASM-IN / ASM-OUT lines, so the Unity-free assembler (S6b) can be replayed offline against the old code. It only reads
    // values the build already has; the two RemoveAll predicates record what they evaluated (AsmNote) and call nothing more
    // (review F10: no extra PlanC). Candidate ids follow object identity (the same object in two lists has one id).
    private static int _asmBuilds;
    private sealed class AsmRec
    {
        public int Build, Depth; public float Tnow0, Tnow = -1f;
        public readonly Dictionary<AICandidate, int> Ids = new Dictionary<AICandidate, int>();
        public readonly Dictionary<int, bool> BodyCan = new Dictionary<int, bool>(), Doable = new Dictionary<int, bool>();
        public int Id(AICandidate c) { if (!Ids.TryGetValue(c, out int i)) { i = Ids.Count + 1; Ids[c] = i; } return i; }
    }
    private static bool AsmNote(AsmRec asm, Dictionary<int, bool> into, AICandidate c, bool value)
    {
        if (asm != null) into[asm.Id(c)] = value;
        return value;
    }
    private static string AsmF(float f) => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    private static string AsmList(AsmRec asm, List<AICandidate> l)
    {
        var parts = new List<string>();
        foreach (var c in l) parts.Add($"{{\"id\":{asm.Id(c)},\"kind\":{ExpJson.S(c.kind)},\"key\":{ExpJson.S(c.key)},\"desc\":{ExpJson.S(c.desc)},\"progress\":{(c.progress ? "true" : "false")},\"comesByItself\":{(c.comesByItself ? "true" : "false")}}}");
        return "[" + string.Join(",", parts) + "]";
    }
    private static void AsmIn(AsmRec asm, AIObservation o, AISkill cur, string curKey, bool free, bool canMine, bool canFight, string noMine, string noFight, HashSet<AICandidate> foodPicks,
        List<AICandidate> lCont, List<AICandidate> lFollow, List<AICandidate> lEnemy, List<AICandidate> lCombat, List<AICandidate> lCraft, List<AICandidate> lLife,
        List<AICandidate> lMine, List<AICandidate> lDig, List<AICandidate> lRemember, List<AICandidate> lItem, List<AICandidate> lExplore, List<AICandidate> lDigExplore, List<AICandidate> lOther, List<AICandidate> lBrute, List<AICandidate> lDoor, List<AICandidate> lEdge, bool combat, bool prefetch)
    {
        var sb = new StringBuilder();
        sb.Append($"{{\"b\":{asm.Build},\"depth\":{asm.Depth},\"goal\":{ExpJson.S(Goal.kind.ToString())},\"free\":{(free ? "true" : "false")},\"closeFight\":{(CloseFight(o) ? "true" : "false")},\"closeFightOff\":{(AITestSwitches.CloseFightOff ? "true" : "false")}");
        sb.Append($",\"cur\":{ExpJson.S(cur == null ? "" : cur.GetType().Name)},\"curKey\":{ExpJson.S(curKey)},\"prefetch\":{(prefetch ? "true" : "false")}");
        var near = o.enemies.FindAll(x => x.dist <= 6f);
        sb.Append($",\"near6\":{near.Count},\"enemy0\":{ExpJson.S(o.enemies.Count > 0 ? o.enemies[0].id.ToString() : "")},\"enemy0Dist\":{ExpJson.S(o.enemies.Count > 0 ? $"{o.enemies[0].dist:F1}" : "")}");
        sb.Append($",\"canMine\":{(canMine ? "true" : "false")},\"canFight\":{(canFight ? "true" : "false")},\"noMine\":{ExpJson.S(noMine)},\"noFight\":{ExpJson.S(noFight)},\"tnow0\":{AsmF(asm.Tnow0)},\"failMemory\":{AsmF(FailMemorySeconds)}");
        sb.Append(",\"lists\":{");
        sb.Append("\"cont\":").Append(AsmList(asm, lCont)).Append(",\"follow\":").Append(AsmList(asm, lFollow)).Append(",\"enemy\":").Append(AsmList(asm, lEnemy));
        sb.Append(",\"combat\":").Append(AsmList(asm, lCombat)).Append(",\"craft\":").Append(AsmList(asm, lCraft)).Append(",\"life\":").Append(AsmList(asm, lLife));
        sb.Append(",\"mine\":").Append(AsmList(asm, lMine)).Append(",\"dig\":").Append(AsmList(asm, lDig)).Append(",\"remember\":").Append(AsmList(asm, lRemember));
        sb.Append(",\"item\":").Append(AsmList(asm, lItem)).Append(",\"explore\":").Append(AsmList(asm, lExplore)).Append(",\"digExplore\":").Append(AsmList(asm, lDigExplore)).Append(",\"other\":").Append(AsmList(asm, lOther));
        sb.Append(",\"brute\":").Append(AsmList(asm, lBrute));   // combat stage 2 (absent in older records = empty)
        sb.Append(",\"door\":").Append(AsmList(asm, lDoor)).Append(",\"edge\":").Append(AsmList(asm, lEdge)).Append('}');   // review F1 / F4 (absent in older records = empty)
        sb.Append($",\"combat\":{(combat ? "true" : "false")},\"combatMax\":{Settings().combatMaxCandidates}");
        var fp = new List<string>(); foreach (var c in foodPicks) fp.Add(asm.Id(c).ToString());
        sb.Append(",\"foodPicks\":[").Append(string.Join(",", fp)).Append(']');
        var fl = new List<string>(); foreach (var kv in _fails) fl.Add($"{{\"key\":{ExpJson.S(kv.Key)},\"count\":{kv.Value.count},\"last\":{AsmF(kv.Value.last)},\"reason\":{ExpJson.S(kv.Value.reason)}}}");
        sb.Append(",\"fails\":[").Append(string.Join(",", fl)).Append(']');
        var lf = new List<string>(); foreach (var x in S._left) lf.Add($"{{\"key\":{ExpJson.S(x.key)},\"t\":{AsmF(x.t)}}}");
        sb.Append(",\"left\":[").Append(string.Join(",", lf)).Append("]}");
        AITestSwitches.Write($"ASM-IN #{asm.Build} {sb}");
    }
    private static void AsmOut(AsmRec asm, List<AICandidate> list, int noBody)
    {
        var sb = new StringBuilder();
        var items = new List<string>();
        foreach (var c in list) items.Add($"{{\"id\":{asm.Id(c)},\"kind\":{ExpJson.S(c.kind)},\"key\":{ExpJson.S(c.key)},\"value\":{ExpJson.S(c.value)},\"desc\":{ExpJson.S(c.desc)}}}");
        string Map(Dictionary<int, bool> m) { var p = new List<string>(); foreach (var kv in m) p.Add($"\"{kv.Key}\":{(kv.Value ? "true" : "false")}"); return "{" + string.Join(",", p) + "}"; }
        sb.Append($"{{\"b\":{asm.Build},\"tnow\":{AsmF(asm.Tnow)},\"setLog\":{ExpJson.S(_setLog)},\"skipped\":{ExpJson.S(_skippedNote)},\"noBody\":{noBody},\"blockNote\":{ExpJson.S(_blockNote)}");
        sb.Append(",\"bodyCan\":").Append(Map(asm.BodyCan)).Append(",\"doable\":").Append(Map(asm.Doable));
        sb.Append(",\"list\":[").Append(string.Join(",", items)).Append("]}");
        AITestSwitches.Write($"ASM-OUT #{asm.Build} {sb}");
    }

    // Walkable tiles in view connected to the AI's tile (objects such as doors are not seen by this flood).
    // Objects with a collider (the core, wires, plants, stations) block their footprint tiles (AIObjects).
    // BFS steps from the AI's tile for every tile of the last ReachableInView (walk length of an in-view walk target)
    private static Dictionary<int2, int> _reachDist => BC._reachDist;
    private static HashSet<int2> ReachableInView(AITileReader tr, AIObservation o, int2 me, HashSet<int2> objBlocked)
    {
        var seen = new HashSet<int2> { me };
        _reachDist.Clear(); _reachDist[me] = 0;
        var q = new Queue<int2>();
        q.Enqueue(me);
        int guard = 0;
        int2[] dirs = { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };
        while (q.Count > 0 && guard++ < 3000)
        {
            var p = q.Dequeue();
            foreach (var d in dirs)
            {
                var n = p + d;
                if (seen.Contains(n) || !AIVision.CanSee(o.pos, n) || !tr.Walkable(n) || objBlocked.Contains(n)) continue;
                seen.Add(n);
                _reachDist[n] = _reachDist[p] + 1;
                q.Enqueue(n);
            }
        }
        return seen;
    }

    // 이동 문 고침 M1b (R1-3b): the flood of ReachableInView that also enters and passes a closed door the walk may pass (in view,
    // a walkable tile, an object's footprint, AIEdge.PassDoorTile: own, team, host book) — AIDoorPass.ReachThroughDoors. It writes no
    // walk lengths (_reachDist stays the shared flood's); asked only by the root choices (DoorReachable)
    private static HashSet<(int x, int y)> ReachableInViewDoors(AITileReader tr, AIObservation o, int2 me, HashSet<int2> objBlocked)
        => AIDoorPass.ReachThroughDoors((me.x, me.y),
            t => { var n = new int2(t.x, t.y); return AIVision.CanSee(o.pos, n) && tr.Walkable(n) && !objBlocked.Contains(n); },
            t => { var n = new int2(t.x, t.y); return AIVision.CanSee(o.pos, n) && tr.Walkable(n) && objBlocked.Contains(n) && AIEdge.PassDoorTile(n); });

    private static string BuildInput(World server, Entity player, AIObservation o, string trigger)
    {
        var sb = new StringBuilder();
        sb.Append($"너는 Core Keeper(2D 탑뷰 채굴·생존 게임) 속 캐릭터 '{AIAgent.Cur.Name}'의 다음 행동 하나를 고른다. 목표를 이루는 데 지금 가장 알맞은 행동을 고르고, 적과 체력 같은 위험도 고려한다.\n");
        string prog = "";
        if (Goal.kind == GoalKind.Gather || Goal.kind == GoalKind.Craft)
        {
            // 선택지 사실 결함 ③ (2026-11-10): say what the count counts (since this step started), with the count then and now
            // 목표 수 규칙: a total step says the bag total (AIGoalCount.TotalLine), a more step the gain since it started
            AIGoals.StepProgress(server, player, out var gcHave, out long got, out int c, out _);
            prog = " — " + (Goal.countIs == AIGoalCount.Total ? AIGoalCount.TotalLine(Goal.itemName, Goal.count, gcHave)
                : ExpeditionReportText.Progress(got, Goal.count, Goal.startCount, c, Goal.kind == GoalKind.Gather && AIExpedition.RestartedSameGoal(Goal)));
            // S2: a gather goal counts the whole carried buffer (worn gear too) while the 가방 line counts the main inventory
            if (Goal.kind == GoalKind.Gather) { AIBody.MainCounts(server, player).TryGetValue(Goal.item, out int m); prog += AIBagText.GoalCountNote(c, m); }
        }
        sb.Append($"목표: {Goal.Text}{prog}.\n");
        // 전투 판단지연 ① 검수 F4·F5 (user: "전투에 필요지 않은 정보는 다 연산에서 빼"): a trimmed combat build's input leaves out
        // the lines no combat choice uses — neither made nor sent: the life list, the gather/move report, the work observation,
        // the bag / outside / old-grave / bag-menu / maintenance lines (the worn gear stays), the search memory, the base, farm
        // and cook lines. The goal, the own state, gear trouble, view, the running action, results, players, the fight and the
        // blocked combat facts stay.
        bool cmTrim = S._cmTrimmed;
        if (!cmTrim)
        {
        // stage 3 T (AIInputTrim): a closed life list says nothing for a goal that never uses it
        if (AILife.Cursor.Open || !AIInputTrim.MenuFree(Goal.kind)) sb.Append(AILife.Report()).Append('\n');
        sb.Append(AIInputTrim.ExpeditionLine(AIExpedition.PromptReport())).Append('\n');   // 토큰 절감 ①: the action model's compact report
        }
        if (Goal.kind == GoalKind.None) sb.Append($"자기 방어 중: 목표는 없지만 {_sdWhy}. 싸우기·피하기·물러나기·먹기·기다리기 가운데 고른다. 위협이 보이지 않으면 자기 방어는 저절로 끝나고, 목표가 없으면 새 적·피해 같은 일이 생길 때까지 다시 묻지 않는다.\n");
        sb.Append($"최근 실행 관측: {ExecutionObservation}.\n");
        string workObs = cmTrim ? "" : AIInputTrim.WorkObservation(AIGoals.Observation, ExecutionObservation);   // stage 3 T
        if (!cmTrim) sb.Append($"작업 관측: {(workObs == "" ? "" : workObs + ". ")}{(AIGoals.MeasuredStep(Goal) ? "이 단계는 완료 조건(수량·도착·결과)이 충족되면 프로그램이 완료함" : "이 단계는 측정 완료 조건이 없어 위쪽 LLM이 끝낼 때를 정함")}. 지금 동작은 stop_action으로 중단하고 목표는 유지할 수 있음. 큰 계획 변경은 request_plan으로 요청.\n");
        sb.Append($"내 상태: 위치 ({o.pos.x:F0},{o.pos.z:F0}), 체력 {o.health}/{o.maxHealth}, 배고픔 {o.hunger}({AIFood.Meaning(o.hunger)}), 손에 든 것 {AIPlanReport.HandText(server, player, o)}.{RunningStateSafe(server, player)}\n");   // 사실 수정 2026-11-09: a running food effect (also on its eat option)
        // 2026-11-08 장비 상태: the same words as the upper LLM's report (Core/AIGearWear), only when a tool / weapon is worn or broken
        { string gearTrouble = ""; try { gearTrouble = AIGearWear.TroubleSummary(AIGearState.Read(server, player)); } catch { } if (gearTrouble != "") sb.Append($"장비 상태: {gearTrouble}.\n"); }
        sb.Append($"보이는 범위(사람 화면 크기 {o.half.x * 2:F0}x{o.half.y * 2:F0}칸, 어둠 미반영): 걸을 수 있는 칸 {o.walkable}, 벽 {o.walls}(광석 {o.ores}), 적 {o.enemies.Count}, 떨어진 아이템 {o.items.Count}.\n");
        if (cmTrim) sb.Append(AIInventory.WornText(server, player)).Append(".\n");   // 검수 F5: of the bag lines only the worn gear
        else
        {
        // N8: the main inventory only (the slots every bag action uses); other slots that are not worn / pouch apart
        var invs = new List<(string, int)>();
        foreach (var kv in AIBody.MainCounts(server, player)) invs.Add((kv.Key.ToString(), kv.Value));
        sb.Append(AIBagText.BagLine(invs)).Append('\n');
        string outside = AIBagText.OutsideLine(AIBody.OutsideMain(server, player), AIInventory.MainStart(server, player), AIInventory.MainEnd(server, player));
        if (outside != "") sb.Append(outside).Append('\n');
        string oldGraves = AIGrave.OldGravesLine();   // N9: own graves in view not offered (loss unknown), one fact line
        if (oldGraves != "") sb.Append(oldGraves).Append('\n');
        sb.Append(AIInventory.PromptLine(server, player)).Append('\n');
        if (AIInventoryMenu.Active || !AIInputTrim.MenuFree(Goal.kind)) sb.Append(AIInventoryMenu.PromptLine()).Append('\n');   // stage 3 T
        string maint = AIMaintenance.Report(server, player);
        if (!AIInputTrim.DropMaintenanceLine(maint, Goal.kind)) sb.Append(maint).Append('\n');   // stage 3 T
        }
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        sb.Append($"지금 하는 일: {(cur == null ? "없음(서 있음)" : $"{cur.Name} {cur.Key} {Time.realtimeSinceStartup - cur.StartTime:F0}초째")}.{(cur != null ? AIBody.DoorStepNote : "")}\n");   // 검수 F7
        if (cur != null && cur.ExecutionObservations.Count > 0) sb.Append($"{AIExecLabel.RunLine(cur.ObservationGoalText, cur.ObservationGoalRevision, cur.Run, AIGoals.GoalRevision, Goal.Text)}에서 관측한 조건: {string.Join(" / ", cur.ExecutionObservations)}.\n");
        if (cur != null) sb.Append($"지금 동작: {(AIMotion.AtBoundary ? "끊기 좋은 때(휘두르기·한 칸 걸음 사이)" : AIMotion.Mid)}. 다른 행동을 고르면 프로그램은 지금 동작이 끝나는 때(게임의 휘두르기 쿨다운·한 칸 걸음·먹기 끝)에 바꾸고, 크게 맞거나 적이 바로 옆에 붙으면 바로 바꾼다.\n");
        if (_held != null) sb.Append($"바꾸기 대기 중: 앞 판단이 '{Trim(_held.desc, 50)}'을(를) 골라 지금 동작이 끝나기를 기다리는 중. 같은 것을 고르면 그대로 바꾸고, 계속하기를 고르면 바꾸지 않는다.\n");
        // combat stage 2 (step-1 part, 3-판단시험.md T4/T6): in a close fight with a charging enemy the history lines (downs this
        // session, damage per hit of this kind, the last four results) pulled the choice toward leaving the fight; there
        // the input says what matters now (the charge facts below, the damage of one charge) and only the latest result.
        // The memory itself is unchanged.
        bool bruteFight = !string.IsNullOrEmpty(BC._bruteObs);
        string swh = SwitchHistory(Time.realtimeSinceStartup, bruteFight);
        if (swh != "") sb.Append(swh + "\n");
        if (bruteFight) sb.Append($"직전 행동 결과: {_recent.Last ?? "없음"}.\n");
        else sb.Append($"최근 결과: {_recent.Text()}.\n");   // 토큰 절감 ④: last 20 in full, earlier ones counted per kind
        sb.Append($"화면에 보이는 다른 플레이어: {AITeammates.Summary(AITeammates.Last)}. 다른 플레이어는 같은 편이라 공격 대상이 아니다.\n");
        if (o.enemies.Count > 0) sb.Append($"전투 상황: 보이는 적 {o.enemies.Count}, 가장 가까운 적 {o.enemies[0].id} {o.enemies[0].dist:F1}칸, 최근 5초 내 체력 변화 {AIVitals.HpChange(5f, Time.realtimeSinceStartup):+0;-0;0}{(bruteFight ? "" : $", 이번 접속 쓰러짐 {AIVitals.Downs}번")}. 프로그램은 스스로 피하거나 물러나지 않는다(고른 행동만 함).\n");
        if (!string.IsNullOrEmpty(BC._postExitLine) && !S._cmOn) sb.Append(BC._postExitLine).Append('\n');   // 전투-근접결함 F7: right after "전투 상황:"
        string swarm = SwarmNote(o); _swarmLog = swarm;
        if (swarm != "") sb.Append(swarm + "\n");
        if (bruteFight) sb.Append(BC._bruteObs);
        if (!string.IsNullOrEmpty(_skippedNote)) sb.Append($"최근 두 번 실패해 잠시 후보에서 뺀 대상: {_skippedNote}.\n");
        if (!cmTrim) sb.Append($"탐색 기억(이 월드): {AIMemory.Summary()}{(Goal.kind == GoalKind.Gather ? $", 그중 목표 품목 광석 {AIMemory.CountOres(Goal.item)}곳" : "")}. 기억은 마지막으로 본 때의 정보다.\n");
        if (cmTrim) { if (!string.IsNullOrEmpty(S._cmBlockNote)) sb.Append($"갈 수 없는 대상: {S._cmBlockNote}.\n"); }   // 검수 F5: its combat facts
        else if (!string.IsNullOrEmpty(_blockNote)) sb.Append($"갈 수 없는 대상: {_blockNote}.\n");
        if (!string.IsNullOrEmpty(S._heldNote)) sb.Append(S._heldNote).Append('\n');   // D2 / 검수 작은 것 8: "선제공격 안 하는 적: …"
        if (S._cmOn && !string.IsNullOrEmpty(S._cmInput)) sb.Append(S._cmInput).Append('\n');   // 전투 선택지정비: the mode, the held weapon, the attack tells
        // 검수 고칠 것 3: a hit with no enemy that could be hitting does not enter the combat mode; it is a fact in the usual set
        else if (!S._cmOn && AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, Time.realtimeSinceStartup))
        { string hc = AIVitals.RecentHurtCause(Time.realtimeSinceStartup); sb.Append(AICombatMode.HurtNoFoe(AIVitals.HpChange(AIBaseGuard.HurtSeconds, Time.realtimeSinceStartup), hc)).Append('\n'); }
        if (!string.IsNullOrEmpty(_edgeMoreNote)) sb.Append(_edgeMoreNote + ".\n");   // recheck N4
        if (!S._cmPrepSkipped && !string.IsNullOrEmpty(_prepNote)) sb.Append($"준비 길(제작): {_prepNote}.\n");   // 7-실기2분석 4번: not in a combat build (no stale line)
        if (!cmTrim)
        {
        string baseLine = AIBase.PromptLine(server, player, o);
        if (baseLine != "") sb.Append(baseLine + "\n");
        string farmLine = AIFarm.PromptLine(server, player, o);
        if (farmLine != "") sb.Append(farmLine + "\n");
        string cookLine = AICook.PromptLine(server, player, o);
        if (cookLine != "") sb.Append(cookLine + "\n");
        }
        sb.Append($"지금 다시 판단하는 이유: {AIInputTrim.Reason(TravelSightingText.Note(trigger, (x, y) => AIVision.CanSee(o.pos, new float2(x, y))), ExecutionObservation)}.");   // 선택지 사실 결함 ④   // stage 3 T
        return sb.ToString();
    }

    // 검수 작은 것 7: the running food effect part never fails the whole decision input
    private static string RunningStateSafe(World server, Entity player)
    {
        try { return AIItems.RunningStateLine(server, player); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("brain: running food effect line failed", e); return ""; }
    }

    private static string BuildJson(string input, List<AICandidate> cands)
    {
        string result = null;
        foreach (var step in BuildJsonSteps(input, cands, value => result = value)) { }
        return result;
    }

    private static IEnumerable<int> BuildJsonSteps(string input, List<AICandidate> cands, Action<string> complete)
    {
        // 할당줄이기 alloc1 A6 (impl-5.md): the builder sized for the whole body at once (it no longer grows chunk by chunk)
        int size = 2048 + (input?.Length ?? 0); foreach (var c in cands) size += 40 + (c.value?.Length ?? 0) + (c.desc?.Length ?? 0);
        var sb = new StringBuilder(size);
        sb.Append("{\"model\":").Append(Q(Settings().model));
        sb.Append(",\"input\":").Append(Q(input));
        sb.Append(",\"questions\":[{\"type\":\"choice\",\"name\":\"action\",\"instructions\":");
        sb.Append(Q($"목표와 지금 상황에서 {AIAgent.Cur.Name}가 다음에 할 선택 하나를 고르시오. 생활 목록 조회는 현재 몸 행동·대기 선택·목표를 유지한다. 몸 동작과 가방 메뉴 선택은 다르다. 인벤토리 진입·분류·물품·인자 선택·뒤로·선택 전체 취소는 선택 단계만 바꾸고 현재 몸 동작과 원래 부탁을 유지한다. 물품 조작은 필요한 인자를 고른 뒤 최종 실행 항목을 골랐을 때만 한다. 현재 상황과 위험을 함께 보고, 지금 하는 행동(계속하기)이 여전히 알맞으면 이어 간다. 새로운 몸 동작을 고르면 그 동작은 처음부터 시작한다. 몇 번 맞으면 쓰러지는지와 가는 쪽이 적 쪽인지를 보고, 쓰러질 위험이 크면 적에게서 멀어지는 행동을 앞에 둔다."));
        sb.Append(",\"choices\":[");
        for (int i = 0; i < cands.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"value\":").Append(Q(cands[i].value)).Append(",\"description\":").Append(Q(cands[i].desc)).Append('}');
            yield return 0;
        }
        sb.Append("]}]}");
        complete(sb.ToString());
    }

    private static string Q(string s)
    {
        // alloc1 A6: the thread's builder again (cleared), not a new one grown from 16 characters for every text: the same text
        var sb = _qsb ?? (_qsb = new StringBuilder(1024));
        sb.Clear().Append('"');
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < 0x20) sb.Append($"\\u{(int)ch:x4}"); else sb.Append(ch);
                    break;
            }
        }
        string q = sb.Append('"').ToString();
        if (sb.Capacity > QKeepChars) _qsb = null;   // a very long text's builder is not kept
        return q;
    }
    [ThreadStatic] private static StringBuilder _qsb;
    private const int QKeepChars = 1 << 16;

    private static string Trim(string s, int n) => string.IsNullOrEmpty(s) || s.Length <= n ? s : s.Substring(0, n) + "…";

    // Ore overlay tile -> dropped object, via the same tile→object map the game uses (null when unknown).
    internal static bool TryOreObject(World server, int tileset, out ObjectID obj)
    {
        obj = ObjectID.None;
        try
        {
            var em = server.EntityManager;
            using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<TileWithTilesetToObjectDataMapCD>()))
            {
                if (q.CalculateEntityCount() != 1) return false;
                var lookup = q.GetSingleton<TileWithTilesetToObjectDataMapCD>().lookup;
                if (lookup.TryGetValue((TileType.ore, (Tileset)tileset), out ObjectDataCD od)) { obj = od.objectID; return true; }
            }
        }
        catch { }
        return false;
    }
}
