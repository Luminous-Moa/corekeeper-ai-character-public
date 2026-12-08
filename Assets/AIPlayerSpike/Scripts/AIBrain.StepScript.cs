// AIBrain — the four common hooks of the step scripts (실행층 정비 ① 설계 6장, 커밋 1; the frame is Core/AIStepScript.cs).
// 이동탐험 커밋 1 (2026-11-13-이동탐험-설계 4-1): the hooks ask a table of areas (_stepAreas: the gather script first, the ①
// rules second, the move rules third — 커밋 4) instead of calling each area's functions by name:
//   StepScriptPickSafe  the end of a choice build, before anything is sent (AIBrain.Loop CompletePreparationSteps)
//   StepScriptApply     the next brain tick, where a model answer is handled
//   StepScriptFrame     every frame of the brain tick
//   StepScriptEnded     every skill end (OnSkillEnded)
// Decides / PickSafe: the first area in the table's order that is on and says it picks this build. Apply / Frame / Ended:
// every area that is on. DropPicks: every area, on or off (as before: a pick made before a switch file appeared is dropped too).
// What the brain loop reads of the area in charge is asked here as well (the same values as the lines it had by name):
//   StepScriptInCharge       an area decides now: nothing is asked ahead, no call cost is checked (gsNow / csNow)
//   StepScriptHeartbeat      the area whose running action is looked at again (the gather script's 5 s; the ① rules keep theirs in CraftScriptFrame)
//   StepScriptKeepGoalDirect the goal's targets all stay direct in this Compose call (the gather script)
// What stays the gather script's own (검수 C7; read only while the gather rules are in charge): GatherScriptWayOut (the build).
// The remembered ores whose way was not found are the member's failure memory's (AIWayLayer.Memory.PlanNoneOut).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static partial class AIBrain
{
    // One area of step scripts as the brain's hooks see it. Optional hooks are skipped when absent.
    private sealed class StepArea
    {
        public string Name;
        public Func<bool> On;                       // whether this area is enabled
        public Func<bool, bool> Decides;            // (prefetch) -> this build is picked by this area
        public Func<World, Entity, float, Preparation, AIObservation, List<AICandidate>, bool> PickSafe;
        public Action<World, Entity, float> Apply;
        public Action<World, Entity, float, bool> Frame;
        public Action<AISkill, float> Ended;
        public Func<string, bool> DropPick;         // the dodge drops a pick not applied yet (true: one was dropped)
        public Func<bool> Heartbeat;                // a running action is looked at again every HeartbeatSeconds, for HeartbeatWhy
        public float HeartbeatSeconds;
        public string HeartbeatWhy;
        public Func<bool> InCharge;                 // the area decides now (no prefetch, no call cost)
        public Func<bool> KeepGoalDirect;           // the goal's targets all stay direct (AIExpedition.KeepGoalDirect)
    }

    // the table's order is the order the areas are asked in; their goal kinds do not overlap (Core AIStepScripts)
    private static readonly StepArea[] _stepAreas =
    {
        new StepArea
        {
            Name = "gather", On = () => true,
            Decides = GatherScriptDecides, PickSafe = GatherScriptPickSafe, Apply = GatherScriptApply, Frame = GatherScriptFrame, Ended = GatherScriptEnded,
            DropPick = why =>
            {
                if (!_gsRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var g) || !(g.Pending || g.Pick != null)) return false;
                var pick = g.Pick;
                g.Pending = false; g.Pick = null; g.Row = null; g.Decision = null;
                ClearUnappliedCommit(g.St, pick);
                AIPlayerSpikeMod.Log($"SCRIPT pick dropped ({why})"); return true;
            },
            Heartbeat = () => GatherScriptInCharge, HeartbeatSeconds = GatherScriptHeartbeatSeconds, HeartbeatWhy = "채집 스크립트 점검",
            InCharge = () => GatherScriptInCharge,
            KeepGoalDirect = () => GatherScriptInCharge,
        },
        new StepArea
        {
            Name = "craft", On = () => AITestSwitches.CraftScript,
            Decides = CraftScriptDecides, PickSafe = CraftScriptPickSafe, Apply = CraftScriptApply, Frame = CraftScriptFrame, Ended = CraftScriptEnded,
            DropPick = why =>
            {
                if (!_csRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var c) || !(c.Pending || c.Pick != null)) return false;
                var pick = c.Pick;
                c.Pending = false; c.Pick = null; c.Row = null; c.Decision = null; c.IdleD = null; c.TidyD = null;
                ClearUnappliedCommit(c.St, pick);
                AIPlayerSpikeMod.Log($"SCRIPT ① pick dropped ({why})"); return true;
            },
            InCharge = () => CraftScriptInCharge || IdleInCharge || TidyWaitInCharge,   // 실기 6 K9: the idle work decides too   // 안 쓰는 물건 정리 X2 ⑥ (false off)
        },
        // 이동탐험 커밋 4 (설계 4-1): the move rules (AIBrain.MoveScript.cs) — third, as in the Core registry (AIStepScripts); for the
        // steps they own only (MoveStepRules.Owns)
        new StepArea
        {
            Name = "move", On = () => true,
            Decides = MoveScriptDecides, PickSafe = MoveScriptPickSafe, Apply = MoveScriptApply, Frame = MoveScriptFrame, Ended = MoveScriptEnded,
            DropPick = why =>
            {
                if (!_msRuns.TryGetValue(AIAgent.Cur.Id ?? "", out var m) || !(m.Pending || m.Pick != null)) return false;
                var pick = m.Pick;
                m.Pending = false; m.Pick = null; m.Row = null; m.Decision = null;
                ClearUnappliedCommit(m.St, pick);
                AIPlayerSpikeMod.Log($"SCRIPT pick dropped ({why}) area=move"); return true;
            },
            Heartbeat = () => MoveScriptInCharge, HeartbeatSeconds = MoveScriptHeartbeatSeconds, HeartbeatWhy = "이동탐험 스크립트 점검",
            InCharge = () => MoveScriptInCharge,
            KeepGoalDirect = () => MoveScriptInCharge,
        },
    };

    private sealed class DebtPickState
    {
        public AICandidate Pick;
        public int Rev;
        public float BackoffUntil;
        public bool Ready;
        public int ReadyFrame = -1;
        public World Server;
        public Entity Player;
    }
    private static readonly Dictionary<string, DebtPickState> _debtPicks = new Dictionary<string, DebtPickState>(StringComparer.Ordinal);
    private static DebtPickState DebtStateOf(string who)
    {
        who = who ?? "";
        if (!_debtPicks.TryGetValue(who, out var st)) _debtPicks[who] = st = new DebtPickState();
        return st;
    }
    private const float DebtStaleBackoff = 10f;

    internal static void ClearDebtPicks()
    {
        if (_debtPicks.TryGetValue(MbWho, out var st)) { st.Pick = null; st.BackoffUntil = 0f; st.Ready = false; st.ReadyFrame = -1; }
    }

    internal static void InvalidateDebtReady()
    {
        if (_debtPicks.TryGetValue(MbWho, out var st)) { st.Ready = false; st.ReadyFrame = -1; }
    }

    // True when no goal/issue/combat/idle-script permits an LLM call, so a debt-only wake with 0 debt left returns to idle.
    private static bool DebtIdleNoLlm(Preparation prepared)
    {
        if (prepared == null || prepared.Prefetch) return false;
        bool running = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running;
        return AIRunGate.IdleHold(running, Goal.kind == GoalKind.None, _inCombat,
            S._needEmergency || prepared.Emergency,
            S._urgentCharge || prepared.Urgent,
            _issuePending, _treeStepNext, ChoiceViewOpen, IdleInCharge || TidyWaitInCharge);
    }

    // Fast short-circuiting guard shared by IdleHold, free-cost check, and StepScriptDecides for automatic basefill debt repayment.
    internal static bool DebtWorkReady()
    {
        DigFillDebt.SyncWorld(AIPlayerSpikeMod.WorldId);
        var d = DigFillDebt.Of(MbWho);
        if (d.Count == 0) return false;
        if (_inCombat || S._needEmergency || S._urgentCharge || AITestControl.Held || ChoiceViewOpen) return false;
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        if (cur != null) return false;
        var st = DebtStateOf(MbWho);
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (now < st.BackoffUntil) return false;
        int frame = UnityEngine.Time.frameCount;
        if (st.ReadyFrame == frame) return st.Ready;
        st.ReadyFrame = frame;
        if (st.Server == null || !st.Server.IsCreated || st.Player == Entity.Null) { st.Ready = false; return false; }
        float3 pos = AIWallData.BodyPos(st.Server, st.Player);
        float minSq = DigFillRules.StandOffTiles * DigFillRules.StandOffTiles;
        float maxSq = DigFillDebt.DebtMaxDist * DigFillDebt.DebtMaxDist;
        bool anyInRange = false;
        foreach (var it in d.Items)
        {
            float dx = it.X - pos.x, dy = it.Y - pos.z;
            float d2 = dx * dx + dy * dy;
            if (d2 >= minSq && d2 <= maxSq) { anyInRange = true; break; }
        }
        if (!anyInRange) { st.Ready = false; return false; }
        st.Ready = AIShare.AvailWallBag(st.Server, st.Player).Count > 0;
        return st.Ready;
    }

    private static bool TryPickBaseFill(World server, Entity player, float now, Preparation prepared, AIObservation o, List<AICandidate> cands)
    {
        var st = DebtStateOf(MbWho);
        st.Server = server; st.Player = player;
        if (now < st.BackoffUntil) return false;
        if (prepared == null || prepared.Prefetch || prepared.Emergency || _inCombat || S._needEmergency || S._urgentCharge || AITestControl.Held || ChoiceViewOpen)
            return false;
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        if (cur != null) return false;
        var d = DigFillDebt.Of(MbWho);
        if (d.Count == 0) return false;
        float3 me = o != null ? o.pos : AIWallData.BodyPos(server, player);
        float minSq = DigFillRules.StandOffTiles * DigFillRules.StandOffTiles;
        float maxSq = DigFillDebt.DebtMaxDist * DigFillDebt.DebtMaxDist;
        AICandidate pick = null;
        float pickDist2 = 0f;
        if (cands != null)
        {
            foreach (var c in cands)
            {
                if (!IsDebtCandidate(c)) continue;
                float dx = c.tile.x - me.x, dy = c.tile.y - me.z;
                float d2 = dx * dx + dy * dy;
                if (d2 < minSq || d2 > maxSq) continue;
                pick = c; pickDist2 = d2;
                break;
            }
        }
        if (pick == null)
        {
            st.BackoffUntil = now + 2f; st.Ready = false; st.ReadyFrame = -1;
            if (string.IsNullOrEmpty(prepared.Key)) _retryAt = Math.Max(_retryAt, now + 2f);
            return false;
        }
        RecordScriptDecision(now, prepared, o, cands);
        st.Pick = pick;
        st.Rev = Revision;
        st.BackoffUntil = 0f;
        AIPlayerSpikeMod.Log($"DECISION #{_reqId} SCRIPT rule=DF-빚메우기 pick={pick.key} dist={(int)Math.Round(Math.Sqrt(pickDist2))}");
        return true;
    }

    private static void ApplyDebtPick(World server, Entity player, float now)
    {
        if (!_debtPicks.TryGetValue(MbWho, out var st) || st.Pick == null) return;
        var c = st.Pick; int rev = st.Rev; st.Pick = null;
        if (rev != Revision || _inCombat || S._needEmergency || S._urgentCharge || AITestControl.Held || ChoiceViewOpen) return;
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        if (cur != null) return;
        string stale = AIActions.Stale(server, player, c);
        if (stale != null)
        {
            st.BackoffUntil = now + DebtStaleBackoff; st.Ready = false; st.ReadyFrame = -1;
            AIPlayerSpikeMod.Log($"SCRIPT DF-빚메우기 stale({c.key}): {stale}");
            _needCall = true; _needReason = "놓인 벽 빚 메우기 재확인";
            return;
        }
        Apply(server, player, now, c);
    }

    // the build is picked by the rules in charge (false: the decision model's flow as before)
    private static bool StepScriptDecides(bool prefetch)
    {
        foreach (var a in _stepAreas) if (a.On() && a.Decides != null && a.Decides(prefetch)) return true;
        return !prefetch && (DebtWorkReady() || DebtIdleNoLlm(S.Preparation));
    }

    // true: a rule picked (nothing is sent); false: this build goes to the decision model
    private static bool StepScriptPickSafe(World server, Entity player, float now, Preparation prepared, AIObservation o, List<AICandidate> cands)
    {
        if (TryPickBaseFill(server, player, now, prepared, o, cands)) return true;
        foreach (var a in _stepAreas) if (a.On() && a.Decides != null && a.Decides(false)) return a.PickSafe != null && a.PickSafe(server, player, now, prepared, o, cands);
        if (DebtIdleNoLlm(prepared))
        {
            _needCall = false;
            S.AskedExecutionRevision = S.ExecutionRevision;
            AIPlayerSpikeMod.Log("SCRIPT DF-빚메우기: no debt candidate left in idle state — returning to idle without LLM call");
            return true;
        }
        return false;
    }

    // Record the observation used by a script decision before its pick is queued for the next tick.
    private static float RecordScriptDecision(float now, Preparation prepared, AIObservation o, List<AICandidate> cands, string partialReason = null)
    {
        S.AskedExecutionRevision = S.ExecutionRevision;
        S.ChoiceLimitNote = null; _onlyWait = 0;
        float prepMs = (float)prepared.Work.Elapsed.TotalMilliseconds;
        S.PrepMs.Add(prepMs); while (S.PrepMs.Count > 2000) S.PrepMs.RemoveAt(0);
        _reqId++;
        S._reqUrgent = false; S._reqUrgentNext = false; S.PrepRestarts = 0;
        _reqStart = now; _reqRev = Revision; _reqTrigger = prepared.Trigger; S._reqEmergency = prepared.Emergency;
        _reqCands = cands; _reqPrefetch = false; _prefetchSkillDone = false;
        AIExpedition.LowerSent(cands);
        _lastCallStart = now; _treeStepNext = false;
        _needCall = prepared.NeedReason != _needReason || prepared.KeptChanges != 0;
        if (partialReason != null) { _needCall = true; _needReason = partialReason; }
        _hpAtLastCall = o.health; _reqHp = o.health;
        _reqAdjacent.Clear();
        foreach (var e in o.enemies) if (e.dist <= KnownNearTiles) _reqAdjacent.Add(e.entity);
        foreach (var e in o.enemies) _seenEnemies.Add(e.entity);
        _callEnemies.Clear();
        foreach (var e in o.enemies) if (e.dist <= Settings().combatRange && !AIEdge.LastAssessedCannotCome(e.entity)) _callEnemies[e.entity] = e.id;
        return prepMs;
    }

    private static void StepScriptApply(World server, Entity player, float now)
    {
        if (AIDetonate.Waiting) return;   // 폭발 벽 2차 2-5 (F3): no pick of the look before the blast is applied while the brain waits
        ApplyDebtPick(server, player, now);
        foreach (var a in _stepAreas) if (a.On() && a.Apply != null) a.Apply(server, player, now);
    }

    private static void StepScriptFrame(World server, Entity player, float now, bool running)
    {
        var ds = DebtStateOf(MbWho); ds.Server = server; ds.Player = player;
        if (!running && !_needCall && S.Preparation == null && _req == null && _queued == null && DebtWorkReady())
        { _needCall = true; _needReason = "놓인 벽 빚 메우기"; }
        // (호스트 문 모든 걸음: the host door look moved to AIBody.Tick — every body frame, any goal, AIBrain.HostDoorFrame)
        foreach (var a in _stepAreas) if (a.On() && a.Frame != null) a.Frame(server, player, now, running);
    }

    // 폭발 벽 2차 R2 (detonate2-design-review-2): the dodge drops a pick the step scripts made from the look before the
    // blast and have not applied yet (CancelPendingChoices keeps it: only a preparation in progress goes there)
    private static bool StepScriptBlockedByCombat => AICombatChoices.On || S._inCombat;

    private static void ClearUnappliedCommit(StepScriptState st, AICandidate pick)
    {
        if (st == null) return;
        var cur = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        if (pick == null || pick.kind != "continue" || cur == null || cur.Key != st.CommitRunKey)
            st.ClearCommit();
    }

    internal static void StepScriptDropPicks(string why)
    {
        if (_debtPicks.TryGetValue(MbWho, out var ds) && ds.Pick != null) { ds.Pick = null; AIPlayerSpikeMod.Log($"SCRIPT DF-빚메우기 pick dropped ({why})"); }
        foreach (var a in _stepAreas) if (a.DropPick != null) a.DropPick(why);
    }

    private static void StepScriptEnded(AISkill s, float now)
    {
        foreach (var a in _stepAreas) if (a.On() && a.Ended != null) a.Ended(s, now);
    }

    // an area decides now: the brain loop asks nothing ahead and checks no call cost (a pick takes no round trip and costs nothing)
    private static bool StepScriptInCharge()
    {
        foreach (var a in _stepAreas) if (a.On() && a.InCharge != null && a.InCharge()) return true;
        return false;
    }

    // a running action is looked at again: the first area that is on and keeps its heartbeat in the brain loop now (null: none);
    // the loop reads its HeartbeatSeconds and HeartbeatWhy
    private static StepArea StepScriptHeartbeat()
    {
        foreach (var a in _stepAreas) if (a.On() && a.Heartbeat != null && a.Heartbeat()) return a;
        return null;
    }

    // the goal's targets all stay direct in the Compose call that follows (read by that call only)
    private static bool StepScriptKeepGoalDirect()
    {
        foreach (var a in _stepAreas) if (a.On() && a.KeepGoalDirect != null && a.KeepGoalDirect()) return true;
        return false;
    }

    // 체력 먹기 (2026-11-25, the user's decision; Core/AIStepScript.cs StepHealRule): what R3 reads of a build — each healing eat
    // row's full heal (the combat script's numbers: AICombatArms.Foods = AICombatDecide.FoodHeal over the food's consumed
    // conditions, cooked dishes included; 0 when its conditions cannot be read — then only the emergency eats it) and the heal
    // still coming from a heal over time running on me. Read only when the build has an eat choice (the two reads cost
    // a bag walk and two queries). The eat row's key is the candidate's (eat:<id>); its item and variation are the candidate's.
    // 배고픔 먹기 순서 (2026-11-25; StepFeedRule, 검수 고침): what R4 / R3 read of each eat row — the hunger one eat fills
    // (AIFood.HungerAdd, cooked dishes by their ingredients), the size of its other effects and whether eating it heals / lowers
    // health (StepFeedRule.Effects over the conditions eating it gives — AICombatArms.GameConds: raw or cooked, as the game
    // makes them), and whether it is a medicine (StepHealRule.IsMedicine: never the step scripts' to eat).
    // 재검수 N3: the conditions table's isPermanent (ConditionInfo.isPermanent — GiantMushroomBuff, AmberLarvaBuff … are permanent
    // without the name ending), read once per condition; the name ending stays a yes
    static readonly Dictionary<string, bool> _condPermanent = new Dictionary<string, bool>(StringComparer.Ordinal);
    static bool ConditionPermanent(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        if (_condPermanent.TryGetValue(id, out bool b)) return b;
        bool r = id.EndsWith("Permanent", StringComparison.Ordinal);
        try { if (Enum.TryParse(id, out ConditionID cid)) { var t = ConditionsTable.GetTable(); if (t != null) r = r || t.GetConditionInfo(cid).isPermanent; } }
        catch (Exception e) { AIPlayerSpikeMod.LogError($"step script: the conditions table's permanent flag of {id} failed", e); }
        _condPermanent[id] = r;
        return r;
    }
    private static void StepFoodFill(World server, Entity player, AIObservation o, List<AICandidate> cands, IEnumerable<StepRow> rows, StepFacts f)
    {
        bool any = false;
        foreach (var r in rows) if (r.Kind == "eat") { any = true; break; }
        if (!any) return;
        var byKey = new Dictionary<string, AICandidate>(StringComparer.Ordinal);
        foreach (var c in cands) if (c.kind == "eat" && c.key != null && !byKey.ContainsKey(c.key)) byKey[c.key] = c;
        try
        {
            foreach (var r in rows)
            {
                if (r.Kind != "eat" || !byKey.TryGetValue(r.Key ?? "", out var c) || c.itemId == ObjectID.None) continue;
                r.HungerAdd = AIFood.HungerAdd(server, c.itemId, c.itemVariation);
                r.Medicine = StepHealRule.IsMedicine(c.itemId.ToString());
                var conds = AICombatArms.GameConds(server, player, c.itemId, c.itemVariation, out _);
                if (conds == null) continue;   // not readable: its effects stay unknown (-1)
                StepFeedRule.Effects(conds, out int sec, out int sum, out bool heals, out bool hurts, ConditionPermanent);
                r.EffectSeconds = sec; r.EffectSum = sum; r.Hurts = hurts;
                if (heals) r.Heal = true;
                r.Medicine = StepHealRule.IsMedicine(c.itemId.ToString(), heals, r.HungerAdd);   // 재검수 N2: a healing drink with no hunger too
            }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("step script: the foods' effect facts failed (R4 eats in the build's order)", e); }
        try
        {
            float eff = AICombatArms.HealEffectiveness(server, player);
            var foods = AICombatArms.Foods(server, player, o.maxHealth, eff);
            foreach (var r in rows)
            {
                if (r.Kind != "eat" || !byKey.TryGetValue(r.Key ?? "", out var c)) continue;
                string id = c.itemId.ToString();
                // a cooked dish's heal is in its cooked conditions, which the row's heal word (AIItems.HealInfo: the raw
                // conditionData) does not see: the full heal says it heals
                foreach (var x in foods) if (x.Id == id && x.Variation == c.itemVariation) { r.Heal = true; r.HealHp = x.Heal; r.HealsOverTime = x.HealsOverTime; break; }
            }
            any = false;
            foreach (var r in rows) if (r.Heal) { any = true; break; }
            if (!any) return;
            var running = new List<(string, int, float)>();
            foreach (var c in AIItems.RunningConditions(server, player)) running.Add((c.id.ToString(), c.value, c.left));
            f.HotPending = StepHealRule.PendingHeal(running, o.maxHealth, eff, out float left);
            f.HotLeft = left;
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("step script: the healing foods' heal failed (R3 eats only in the emergency)", e); }
    }
}
