// AIBrain motion-boundary switching, queued/held action application and no-goal self-defence.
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
        public bool _sd;
        public float _sdStart;
        public float _sdLastThreat;
        public float _sdLastCheck;
        public int _sdCalls0;
        public int _sdHp0;
        public int _sdDowns0;
        public int _sdEpisodes;
        public string _sdWhy = "";
        public AICandidate _held; public int _heldId, _heldRev; public float _heldAt, _heldReqStart;
        public int _reqHp = -1; public readonly HashSet<Entity> _reqAdjacent = new HashSet<Entity>();
        public float _lastEmergencyCheck;
        public int Switches, SwitchBoundary, SwitchEmergency, SwitchMid, SwitchShort, SwitchIdle, Held, HeldDropped, ContinueChosen, Kills, Reversals;
        public readonly List<(string key, float t)> _left = new List<(string, float)>();
        public readonly List<(float t, string from, string to, float ran, string how, string toKind, string fromKind)> _switches = new List<(float, string, string, float, string, string, string)>();
        public AICandidate _nextHit; public AISkill _nextHitFor; public int _nextHitId, _nextHitRev; public float _nextHitReq; public bool _nextHitNow;
    }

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
    private static float _heldAt { get => S._heldAt; set => S._heldAt = value; }
    private static int _reqHp { get => S._reqHp; set => S._reqHp = value; }
    // TEST ONLY (review-2d1a-4 중-3): a test command set the health (hp N / hp onehit / wait onehit) — the health the decision
    // model's '체력 감소' triggers compare with (the last call's, the request in flight's) is set to it too, so the set health is
    // not read as a loss when hold is let go. Only references already held (> 0) are moved; none is made.
    internal static void TestHpBaseline(int hp) { if (_hpAtLastCall > 0) _hpAtLastCall = hp; if (_reqHp > 0) _reqHp = hp; }
    private static HashSet<Entity> _reqAdjacent => S._reqAdjacent;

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
            _held = c; _heldId = _reqId; _heldAt = now; S._heldReqStart = _reqStart; S._heldRev = _reqRev;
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
        string stale = S._heldRev != Revision ? $"목표가 바뀜(rev {S._heldRev}→{Revision})" : StaleReason(server, player, now, c, now - S._heldReqStart, S._heldRev);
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
    internal static float _sdLastThreat { get => S._sdLastThreat; set => S._sdLastThreat = value; }
    internal static int _sdEpisodes { get => S._sdEpisodes; set => S._sdEpisodes = value; }
    private static string _sdWhy { get => S._sdWhy; set => S._sdWhy = value; }

    // Returns true while a self-defence episode runs (the normal decision loop then runs with combat candidates only).
    private static bool SelfDefence(World server, Entity player, float now)
    {
        if (now - S._sdLastCheck < 0.5f) return _sd;
        if (AITestControl.Held) return _sd;   // TEST ONLY /ai hold: no episode start or end (no call mark, no soft stop of a body action)
        S._sdLastCheck = now;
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
        float sdQuiet = _sd && AICombatChoices.AllKilledAt >= _sdStart && !AICombatChoices.On && near == null && !hurt ? 0f : 3f;
        var ev = AIBaseGuard.DefenceStep(ref on, ref lastThreat, near != null, hurt, now, sdQuiet);
        _sdLastThreat = lastThreat;
        if (ev == AIBaseGuard.DefenceEvent.None) return _sd;
        if (ev == AIBaseGuard.DefenceEvent.Started)
        {
            _sd = true; _sdStart = now; S._sdCalls0 = Calls; S._sdHp0 = hp; S._sdDowns0 = AIVitals.Downs; _sdEpisodes++;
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
    internal static void SelfDefenceEnd(World server, Entity player, float now, string sdWhy, string modeWhy, string stopWhy)
    {
        _inCombat = false; _sd = false; _sdWhy = sdWhy; _issuePending = false;
        AICombatChoices.End(modeWhy);   // 전투 선택지정비: the same 3 s rule; the mode ends with the episode
        // 재검수 R5: with no goal nothing would judge a fight action left running (chase, retreat): stop it softly.
        if (Goal.kind == GoalKind.None && AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running && !(AIBody.Current is GroundFixSkill))   // the pit fill is not a fight action (AIFarmGroundFixRun.Owns holds it)
            AIBody.Stop(server, player, now, stopWhy);
    }
}
