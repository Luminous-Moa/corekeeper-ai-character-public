// AIBrain decision tick, watches, charge anticipation, combat episode tracking and frontier job completion.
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
        public float _lastEtaCheck;
        public int ExecutionRevision, AskedExecutionRevision;
        public string ExecutionReason = "";
        public int ExecutionGoalRevision = -1, ExecutionRun;
        public string ExecutionGoalText = "";
        public bool _needBreach;
        public float _lastWatch;
        public Entity _aliveBody;
        public float _lastTravelWatch = -999f;
        public bool _cOn; public float _cStart; public int _cCalls0, _cLat0, _cN; public long _cTok0;
        public int _cSw0, _cSwB0, _cSwE0, _cSwM0, _cSwS0, _cSwI0, _cHeld0, _cHeldDrop0, _cCont0, _cKills0, _cDowns0, _cHp0, _cPrep0;
        public int _cRev0;
        public int _chargeSeen; public bool _urgentCharge; public float _urgentAt; public int _lastTokens; public int ChargeTriggers, ChargeAborts;
        public readonly List<AIChargeWatch.Anticipation> _chargePend = new List<AIChargeWatch.Anticipation>();
    }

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
        if (AICombatChoices.BlockSince >= 0f) AICombatChoices.AfterBlock(server, player, now);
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
        if (_inCombat && now - S._lastEmergencyCheck >= 0.1f)
        {
            S._lastEmergencyCheck = now;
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
        if (AIFarmGroundFixRun.Owns(server, player, now)) return;   // the ground fix: a pit it left filled first by a member at its step boundary (same rules as the widen line above)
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
        if (!ssNow && S.Preparation == null && running && !AIInventoryMenu.Active && !_needCall && _queued == null && _prefetchFor != AIBody.Current && now >= _retryAt && now - S._lastEtaCheck >= 0.1f)
        {
            S._lastEtaCheck = now;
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
        if (running && now - S._lastWatch >= 0.5f)
        {
            S._lastWatch = now;
            var gathering = AIBody.Current as AIGatherSkill;
            var o = AIObservation.Take(server, player, gathering != null);
            gathering?.ObserveDiscoveries(o);
            // 단계 3: enemies that cannot come do not make a fight; 전투 선택지정비: the reading goes through the combat mode (3 s end)
            _inCombat = AICombatChoices.Observe(server, AIEdge.ObserveAnyThreat(server, player, o.enemies, Settings().combatRange) || CombatScriptRangedOpenAny(now), now, "watch");   // 재실기 결함 1: an open-line straight shooter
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
        if (!running && now - S._lastWatch >= 0.25f)
        {
            S._lastWatch = now;
            var threats = new HashSet<Entity>();
            // 전투-동료보호: out to the view's corner, so an enemy after the host / a mate in view starts the mode while idle too
            // (beyond the combat range ObserveThreat checks only that guard rule)
            float2 vh = AIVision.HalfExtents();
            foreach (var enemy in EnemiesWithin(server, player, math.max(Settings().combatRange, math.length(vh))))
                if (AIEdge.ObserveThreat(server, player, enemy.e, enemy.id, server.EntityManager.GetComponentData<LocalTransform>(enemy.e).Position, enemy.d, Settings().combatRange)) threats.Add(enemy.e);
            _inCombat = AICombatChoices.Observe(server, threats.Count > 0 || CombatScriptRangedOpenAny(now), now, "idle watch");   // 재실기 결함 1   // 전투 선택지정비: the combat mode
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
            S._needEmergency, S._urgentCharge, _issuePending, _treeStepNext, ChoiceViewOpen, IdleInCharge || TidyWaitInCharge || DebtWorkReady()))   // 안 쓰는 물건 정리 X2 ⑥: the 정리 전용 대기 too (false off)
        { _needCall = false; S.AskedExecutionRevision = S.ExecutionRevision; return; }
        if (!S._needEmergency && !S._urgentCharge && (IdleRetryHold(now) || TidyWaitRetryHold(now))) return;   // 안 쓰는 물건 정리 X2 ⑥: its own wait (false off)   // 반영 확인 G2-a: the ① idle work's own wait after a stale pick (false with craftscript.off and whenever it is not in charge)
        // 2026-11-08 user decision: no per-minute caps. Out of combat the floors from the last call start stay (a running
        // action minGapSeconds, idle idleGapSeconds); in combat and right after a tree step (expedition/life/bag menu
        // navigation) there is no floor.
        // 검수 S3: a run standing at a block, an end or a branch is a resting body (idle floor), not a moving one.
        bool standing = AIBody.Current is TravelSkill run && !run.Moving;
        float gap = _inCombat || _treeStepNext ? 0f : running && !standing ? Settings().minGapSeconds : Settings().idleGapSeconds;
        if (now - _lastCallStart < gap && !S._urgentCharge) return;   // combat stage 2: a charge anticipation aimed at me asks at once
        if (!ssNow && !DebtWorkReady() && !CostAllows(now)) return;   // 채집 스크립트: a pick costs nothing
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
    internal static void CombatTrack(float now, bool inCombat, string why)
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
}
