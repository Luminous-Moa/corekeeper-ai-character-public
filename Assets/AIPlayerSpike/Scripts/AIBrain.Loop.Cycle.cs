// AIBrain decision request dispatch, preparation completion, scene capture, response handling and action apply.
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
        public string ChoiceLimitNote;
        public float _lastAnswerAt = -1f;
        public float _queuedReqStart;
        public int _queuedRev;
        public string _runKey = ""; public bool _runProgress = true;
        public FailKind _failKind; public float _blockedSince = -1f; public int _blockedFails;
        public int AnsReceived, AnsStarted, AnsContinued, AnsQueued, AnsHeldReplaced;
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
            ExploreOptions = _exploreOptions, ExploreFrontierNote = _exploreFrontierNote,
            SkippedNote = _skippedNote, PrepNote = _prepNote, GatherFacts = S._gatherFacts,
            BlockNote = _blockNote
        });
        if (goalsAfter) yield break;
        yield return R2Split;   // 모드성능2 R2: live-4 cands:assemble>complete:json (the goal check | the script's pick, the catalog check | the input)
        // 채집 스크립트 2026-11-11: while the script is in charge of a gather step this build is not sent — the script picks
        // one of its choices (AIBrain.GatherScript.cs); the next brain tick applies the pick where an answer is handled.
        // The list's "premise lost" report below is not made then: the script asks upward itself, after its own tries.
        if (StepScriptDecides(prefetch) && StepScriptPickSafe(server, player, now, prepared, o, cands)) yield break;
        _skippedNote = AIWayLayer.Choices.LeaveOutLate(cands, _skippedNote);   // a step script's build that goes to the decision model: what the failure memory leaves out goes now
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
        string input = AIChoiceTails.Cut($"관측 시점: 게임 시간 {o.time:F2}초, 경로·후보는 이 관측 위치 기준(준비 경과 {Time.realtimeSinceStartup - o.time:F2}초). 실행 시 실제 대상·경로를 다시 확인한다.\n" + BuildInput(server, player, o, trigger, cands));
        inputSection.Dispose();
        yield return R2Split;   // 모드성능2 R2: the input | the request body (complete:json)
        S.AskedExecutionRevision = S.ExecutionRevision;
        string json = null;
        AIFrameProf.Phase = "complete:json";
        foreach (var part in BuildJsonSteps(input, cands, value => json = value)) yield return part;
        AIFrameProf.Phase = "complete:validate";
        foreach (var step in ValidatePreparation(prepared)) yield return step;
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
        AICombatChoices.ChoiceLog(chosen);   // 전투 선택지정비: the combat-mode choice category (실기 성향)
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
            try { reason = AIStallText.Replan(AIGoals.Observation, AIExpedition.GoalWaysText(), _blockNote, AIExpedition.LastLookText()); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("brain: re-plan facts failed", e); reason = AIStallText.Replan(AIGoals.Observation, "", _blockNote, ""); }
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
}
