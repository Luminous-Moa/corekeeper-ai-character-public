// AIPlanner — the result of a step or a goal that ended, applied in one place (Settle). Core/AIStepResult decides it (Decide) from
// the facts the end path gives and orders what is done with it (SettleSteps); this file does it: the last result (the report's goal,
// last_ended and why_ended), the plan going on or ending, a blocked step's stop and its report, the host instruction it carried,
// one short event line (the reason in full is in why_ended only).
using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

public static partial class AIPlanner
{
    // where a result's basis is read from (one place)
    internal static IStepBasis Basis = new StepBasisWay(AIWayLayer.Memory.Of);

    // the planner's facts of an end: step k of n of the plan that owns the source, a step code put in (soft, by code), the times, the basis
    internal static StepResult DecideNow(StepEndIn x)
    {
        if (S.Plan.Owns(x.Source))
        {
            var cur = S.Plan.Current;
            x.InPlan = true; x.PlanAt = S.Plan.Index + 1; x.PlanOf = S.Plan.Count;
            x.ByCode = cur != null && S.Plan.ByCode.Contains(cur);
            x.Soft = AIPlanShare.Soft(S.Plan.KindOf(cur));
        }
        x.At = Time.realtimeSinceStartup; x.Unix = UnixNow;
        x.Carried = CarriedIds(x.Source);   // the orders its source follows now (Settle's OrderNote closes them after this)
        x.Basis = Basis.Of(x).Words;
        var r = AIStepResult.Decide(x);
        // a plan step's goal cleared outside the plan: its end was the last end (Cleared) — the Orphaned result, made as before, takes
        // what the report shows of it, so the end is shown once (not for an older end of the same plan)
        var lc = AIGoals.LastCleared;
        if (x.Path == StepPath.Orphaned && lc.Result != null && lc.Source == x.Source && ReferenceEquals(LastEnd, lc.Result)) AIStepResult.TakeCleared(r, lc.Result);
        return r;
    }

    // The one place a result is applied. queue: a report inside Apply waits as the next one (a received plan's step 1, 지킬 것 6).
    internal static void Settle(World server, Entity player, StepResult r, bool queue = false)
    {
        if (K3SideOwns(r.Source)) { K3SideEnded(server, player, r.Outcome == "completed", null, r.What); return; }   // the K3 side goal is never a step result
        string trigger = r.Trigger ?? "goal_done";
        if (HostStoreGoOn(server, player, trigger, r.Step, r.Source)) return;   // 상자분류정리 K5: a host store done with a share left → the next share
        bool done = r.Outcome == "completed" || r.Path == StepPath.Defer;
        bool ended = done || r.GoesOn;   // not a block for the host instruction it carried, nor for the idle work after a plan's end
        bool inPlan = S.Plan.Owns(r.Source);
        float now = Time.realtimeSinceStartup;
        if (inPlan)
        {
            AIShare.OwedStoreEnded(S.Plan.Current, done);   // K5b N3: a store of another's share into a base chest ended — its watch ends
            if (AIPlanHoldRules.LineEnds(S.HoldLine.text, S.Plan.Current?.Text ?? r.Step, ended)) S.HoldLine = default;   // that step ended: its blocks count from 1 again
            if (r.Path == StepPath.SoftFail) SoftSide(r);
            // the side work of a step that ended well (a soft step that was the last ends the plan as done)
            if (done || r.Path == StepPath.SoftFail && !S.Plan.HasNext) DoneSide(server, player, r, now);
        }
        bool handled = false, k3Asks = false;
        if (inPlan && r.Holds)
        {
            handled = CodeHandles(server, player, r, trigger, now);
            k3Asks = !handled && K3Flow.Asks(AITestSwitches.CraftScript, trigger, S.Plan, S.K3);
        }
        RunSteps(server, player, r, AIStepResult.SettleSteps(r, inPlan, inPlan && !S.Plan.HasNext, handled, k3Asks), new SettleRun { Trigger = trigger, Done = done, Ended = ended, Queue = queue });
    }

    private sealed class SettleRun { public string Trigger; public bool Done, Ended, Queue; public PlanStep Gather; }

    // the steps of a result in their order (Settle; K3HoldThen runs the ones after the K3 decision)
    private static void RunSteps(World server, Entity player, StepResult r, List<SettleStep> steps, SettleRun c)
    {
        string trigger = c.Trigger; bool done = c.Done, ended = c.Ended, queue = c.Queue;
        float now = Time.realtimeSinceStartup;
        foreach (var step in steps)
        {
            switch (step)
            {
                case SettleStep.RecordLast: RecordLast(r); break;
                case SettleStep.CodeHandled: return;
                case SettleStep.K3Decide:
                    // 제작 K3 손 규칙: a craft step blocked for want of materials — mine the raw material while the answer is awaited, or wait for the way read
                    if (K3Blocked(server, player, r)) return;
                    break;
                case SettleStep.Hold: HoldNow(server, player, r, now); break;
                case SettleStep.TidyHeld: BagTidyHeld(); break;
                case SettleStep.OrderNote: S.Orders.GoalEnded(r.Source, ended, r, OnOrderChanged); break;   // the note: this result's words when a report is built
                case SettleStep.EventLine: AddResultEvent(r); break;
                case SettleStep.Report:
                    if (queue) { if (_pendingTrigger == null || PlanInbox.Priority(trigger) > PlanInbox.Priority(_pendingTrigger)) _pendingTrigger = trigger; _retryAt = now; break; }
                    if (!Auto && string.IsNullOrEmpty(r.Source)) break;   // a real goal ended with auto off: reported only with a source
                    if (S._owedPlanTrigger != null && trigger == S._owedPlanTrigger && _req != null) break;   // owed (실게임3 M1): the answer on the way decides
                    Report(server, player, trigger);
                    break;
                case SettleStep.IdleOrK3Side:   // while the answer is awaited: the K3 side gather (a yes), else the idle work (the held plan is kept)
                    if (c.Gather != null) K3SideStart(server, player, c.Gather); else IdleStart(server, player, $"{r.Step}: {r.Word}");
                    break;
                case SettleStep.Advance:
                    if (done && PauseNow(server, player, r, trigger, now)) return;
                    AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{S.Plan.Current?.Text}' {r.Outcome} ({trigger}); next '{S.Plan.Rest()[0].Text}' without a call");
                    S._shareWalkDirty |= r.Path == StepPath.SoftFail || r.Path == StepPath.EmptyPass;
                    S._planNext = true;
                    return;
                case SettleStep.PlanEnd:
                    if (S.Plan.Count > 1) trigger = "plan_done";
                    // a report sent while this plan ran is on the way (실게임3 M1): its answer is not stale for this end, and the plan_done /
                    // goal_done call is owed instead of sent — the answer decides (AIPlanRules.OwedCallGoes)
                    if (_req != null && S._reqPlanSource != null && S._reqPlanSource == S.Plan.Source) { S._planEndedSource = S.Plan.Source; S._owedPlanTrigger = trigger; }
                    AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: plan of {S.Plan.Count} steps done{(S._owedPlanTrigger != null ? $" (report #{_reqReport} about it on the way: {trigger} owed, not sent)" : "")}");
                    if (S.Plan.Count > 1) AddEvent($"계획 {S.Plan.Count}단계를 모두 끝냄", true);   // the last step's own line (EventLine) names it
                    BagTidyPlanDone(S.Plan.Source);   // 안 쓰는 물건 정리 X2: the end report's tidy_ask mark (가), the plan's stash names end
                    S.Plan.Clear();
                    break;
                case SettleStep.IdleStart:
                    // 사용자 플레이 3 A2: a plan / goal ended well with auto off — the idle work starts, so the periodic look keeps asking
                    if (AITestSwitches.CraftScript && AIIdleWork.StartAfterDone(Auto, ended, S.Plan.Active, AIBrain.Goal.IsReal, S.Idle.Active, r.Source)) IdleStart(server, player, $"{r.Step}: 끝남", true);
                    break;
            }
        }
    }

    // A plan step whose aim already holds when it would start (a goto or home where it stands: the Met mark): passed over as
    // done — its check's words are the completion (why_ended); the plan goes on without a call, a last step ends the plan
    private static void StepMet(World server, Entity player, PlanStep st, string words, bool queue)
    {
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{st.Text}' passed over: already met — {words}");
        Settle(server, player, DecideNow(new StepEndIn { Path = StepPath.Finished, Step = st.Text, Source = S.Plan.Source, GoalDo = st.Do, Detail = words, DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = EndedGoal.Of(st), Shown = StepShown(st) }), queue);
    }

    // A block the code handles itself (no stop, no report): a step done first goes back to its place (제작 Celeris K1), a route step
    // tries the rest with another chest (상자분류정리 K5, twice per original), a K3 gather that lost its goal is passed over
    private static bool CodeHandles(World server, Entity player, StepResult r, string trigger, float now)
    {
        if (r.Path == StepPath.CannotStart) return false;
        if (S.Plan.IsFirst(S.Plan.Current) && K1PutBack(server, player, now, "blocked", r.Path == StepPath.Orphaned ? r.What : $"{trigger}: {r.What}")) { r.Handling = "제자리로 되돌림"; return true; }
        if (r.Path == StepPath.Orphaned) return false;
        if (RouteBlocked(server, player, trigger, r.What, out bool retriedOtherChest)) { if (retriedOtherChest) r.Handling = "다른 상자로 다시"; return true; }
        return false;
    }

    // the side work of a step that ended well: the take's wait ends (K1), a put of this plan noted (제련 겹침), a step done first is done,
    // the owed deposit / the tidy at the plan's end (공용생활 큐), the route's rest (상자분류정리 K5)
    private static void DoneSide(World server, Entity player, StepResult r, float now)
    {
        K3SinceStep();   // K3 실기 결함 1: a code smelt put of the K3 plan that ended done
        K1TakeDone(now);
        OverlapPutDone(r.Source, r.Step);
        if (S.Plan.IsFirst(S.Plan.Current)) S.Plan.FirstDone();
        ShareAfterDone(server, player, r.Step, r.Source);
        RouteDone(server, player, S.Plan.Current);
    }

    // 재실기 N7: the step took results into the bag no later step uses — the plan waits and asks once
    private static bool PauseNow(World server, Entity player, StepResult r, string trigger, float now)
    {
        string unused = AISmelt.UnusedAfterStep(r.Source, r.Step);
        if (S.SmeltOv.DeferEnd != null) unused = null;
        if (!AIPlanRules.PauseAfterStep(unused, S.Plan.HasNext, UpperAskable(now))) return false;
        var rest = S.Plan.Rest().ConvertAll(x => x.Text);
        S.Plan.Pause(AISmeltRules.PauseNote(unused, rest)); S._pausedAt = now; S._pauseReport = 0;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{S.Plan.Current?.Text}' ended ({trigger}) and took {unused} that no later step uses; next '{rest[0]}' waits for the upper LLM ({AIPlanRules.PauseTrigger})");
        Report(server, player, AIPlanRules.PauseTrigger);
        return true;
    }

    // The plan is held at the blocked step until the answer (AIPlanHold): the n-th block of the same held step's line.
    // A held plan is not walked again (ShareWalkTick), so its walk record must fit the queue it is held with. A step that cannot
    // start right after Advance is held in the same tick, while the record still names the step before: it is walked here once,
    // before Hold, while the plan still runs at the step it is held at (the walk reads the running plan) — the claims stay.
    private static void HoldNow(World server, Entity player, StepResult r, float now)
    {
        string text = S.Plan.Current?.Text ?? r.Step, ground = AIAreaVerdict.Sign(r);
        int n = S.HoldLine.text == text ? S.HoldLine.n + 1 : 1;
        if (n >= 2 && r.Path == StepPath.AreaEnd) r.Change = ground == S.HoldLine.ground ? "땅이 지난 막힘 때와 같음" : "땅이 지난 막힘 때와 달라짐";
        S.HoldLine = (text, n, ground); r.Nth = n;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: held at step {S.Plan.Index + 1}/{S.Plan.Count} '{text}' (nth {n}); the rest waits for the answer ({S.Plan.Rest().Count} steps)");
        if (!S.Plan.WalkFits(AIShare.MyWalk)) PublishShareWalk(server, player);
        S.Plan.Hold(r, now);
        S._planNext = false;
    }

    // A keep / ask answer to a held plan (an answer to a report sent before it was held does not count: Stay).
    // Never a start or a report inside Apply: again and accept move on at the next tick (StartNextStep).
    private static HeldAnswerOutcome HeldAnswer(World server, Entity player, float now, string decision, PlanAnswer an)
    {
        var act = AIPlanHoldRules.OnAnswer(decision, an != null && an.HasStep, an != null && an.StepStop, AIPlanHoldRules.Seen(_reqReport, S.Plan.Held.FirstReport));
        if (act == AIPlanHoldRules.HeldAct.Stay) return HeldAnswerOutcome.NotHandled;   // the held plan stays; a step of the answer goes as before (refused: no step now)
        var held = S.Plan.HeldStep;
        if (act == AIPlanHoldRules.HeldAct.RejectCount) { NoteRejected(AIPlanHoldRules.CountRefused); return HeldAnswerOutcome.Rejected; }
        if (AIBrain.Goal.IsReal && AIBrain.Goal.source != S.HeldK3Source) { NoteRejected(AIPlanHoldRules.OtherGoalRefused(AIBrain.Goal.Text)); return HeldAnswerOutcome.Rejected; }
        K3SideEnd(server, player, now, act == AIPlanHoldRules.HeldAct.Resume ? "keep" : "accept");   // the K3 side gather ends first (its goal cleared, noted)
        if (S.Idle.Active) S.Idle.Stop(act == AIPlanHoldRules.HeldAct.Resume ? "붙잡힌 단계를 다시 함" : "붙잡힌 단계를 받아들임");
        if (act == AIPlanHoldRules.HeldAct.Resume)
        {
            S._c5Used.Remove(held);   // the held step gets its C5 again, as at its first start
            S.Plan.ResumeHeld();
            S._planNext = true;
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: resumes held step {S.Plan.Index + 1}/{S.Plan.Count} '{held?.Text}' (next tick; report #{_reqReport})");
            return HeldAnswerOutcome.Resumed;
        }
        var res = S.Plan.Held.Result; string src = S.Plan.Held.Source;
        if (res != null) res.AcceptedBy = _reqReport;
        S.HoldLine = default;
        if (!S.Plan.AcceptHeld())
        {
            // the held step was the last: the plan closes by this answer, no call
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: accepts held step '{held?.Text}' (report #{_reqReport}); plan closed by acceptance (no plan_done)");
            BagTidyPlanDone(src);
            IdleStart(server, player, $"{held?.Text}: 받아들임", true, endReport: false);   // no end report goes (the IDLE line says so)
            return HeldAnswerOutcome.AcceptedClosed;
        }
        S._planNext = true;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: accepts held step {S.Plan.Index + 1}/{S.Plan.Count} '{held?.Text}' (report #{_reqReport}); next '{S.Plan.Rest()[0].Text}' on the next tick");
        return HeldAnswerOutcome.AcceptedNext;
    }

    // a Settled result is the last end (the report's goal / last_ended / why_ended)
    private static void RecordLast(StepResult r)
    {
        LastEnd = r;
        AIPlayerSpikeMod.Log($"STEP-RESULT {AIAgent.Cur.Name}: {(r.InPlan ? $"{r.PlanAt}/{r.PlanOf} " : "")}'{r.Step}' {r.Outcome}{(r.DoneM >= 0 ? $" (된 칸 {r.DoneN}/{r.DoneM})" : "")}{(r.Cls != "" ? " cls=" + r.Cls : "")} trigger={r.Trigger ?? "-"}{(r.Handling != "" ? " handling=" + r.Handling : "")}{(r.By != EndBy.None ? $" (the Cleared end by={r.By} → {r.Path})" : "")}");
    }

    // A goal that ended outside Settle (a replace, a hold, /ai stop, /ai goal 없음, a code restart, a new plan whose first step cannot
    // start; AIGoals.ClearGoal with no result and SetGoal over a running goal): its end is the last end — the report's goal,
    // last_ended and why_ended show it as they show a Settled result. No report, no Settle step.
    // The K3 side gather beside a held plan is not an end (the held step's block stays the last end). null: not recorded. why: the reason
    // the report shows (after the result word); sameAgain: a replace by the same goal (last_ended hides it beside that goal in its frame).
    // Its orders: the ones the goal was set with, the ones its source follows now, and ordersBefore (read before the ending place
    // closed them: /ai stop). byAnswer: the answer being applied made this end — the end takes that answer (last_decision's report and
    // why), and why_ended points to last_decision for its reason.
    internal static StepResult NoteCleared(AIGoal g, string outcome, EndBy by, string why, float at, bool sameAgain = false, int[] ordersBefore = null, bool byAnswer = false)
    {
        if (g == null || !g.IsReal || K3SideOwns(g.source)) return null;
        var r = AIStepResult.Cleared(outcome, by, why, string.IsNullOrEmpty(g.stepText) ? g.Text : g.stepText, g.source, at, UnixNow, AIStepResult.OrdersOf(g.hostOrders, CarriedIds(g.source), ordersBefore));
        r.SameAgain = sameAgain; r.Ended = EndedOf(g);
        if (byAnswer && LastAnswer != null) { r.Answer = LastAnswer.Report; r.AnswerWhy = LastAnswer.Why; }
        LastEnd = r;
        AIPlayerSpikeMod.Log($"STEP-RESULT {AIAgent.Cur.Name}: '{r.Shown}' {r.Outcome} path=Cleared by={by}");
        return r;
    }

    // the values of a goal as it ends (StepResult.Ended: AIGoals.EndIn, NoteCleared); the bridge reads them as body goal_facts.last
    internal static EndedGoal EndedOf(AIGoal g)
        => g == null || !g.IsReal ? null : new EndedGoal { Do = AIGoalKinds.Of(g.kind)?.WireName ?? "", Item = g.item == ObjectID.None ? "" : g.item.ToString(), Mode = g.mode ?? "", Slot = g.slot };

    // a goal source an answer's set gives (the set branch of the answer apply: "llm:<member>#<report>"), of the answer last_decision holds
    internal static bool IsAnswerSource(string source) => LastAnswer != null && source == $"llm:{AIAgent.Cur.Id}#{LastAnswer.Report}";

    // the ids of the host orders a goal source follows now (an end's orders; /ai stop reads them before Disable closes them)
    internal static int[] CarriedIds(string source) => S.Orders.Carried(source).ConvertAll(o => o.Id).ToArray();

    // a plan step's words as the report shows them (plan.now / next): its text and the code's mark. plan.now's 'done first' mark
    // (AIPlanQueue.FirstMarkOf) is left out: it says what the running plan does next, not what the step is, and an end shows these words
    internal static string StepShown(PlanStep st) => st == null ? "" : st.Text + AIPlanCode.ReportMark(S.Plan.KindOf(st));
    // the words of a goal set with this source: the plan's step now when the plan owns it (ApplyStepExtras sets the step it started)
    internal static string StepTextOf(string source) => S.Plan.Owns(source) && S.Plan.Current != null ? StepShown(S.Plan.Current) : "";

    // one short event line per result; a result pushed out before its report went turns its short line into the detailed one. The
    // goal's completion observation with the result's own words (its completion basis, a range's verdict words) is not said twice.
    private static void AddResultEvent(StepResult r)
    {
        AIPlanRules.DropResultObservation(_events, r.What);
        AIPlanRules.DropResultObservation(_events, r.Basis);
        int i = S.LastEventLine == null ? -1 : _events.FindLastIndex(x => ReferenceEquals(x, S.LastEventLine));   // the line this put in (not one with the same words)
        if (i >= 0 && S.LastEventOf != null) _events[i] = AIStepResult.EventLine(S.LastEventOf, true);
        string line = AIStepResult.EventLine(r, false);
        AddEvent(line, true);
        S.LastEventLine = line; S.LastEventOf = r;
    }

    // An order event (OnOrderChanged): a change an answer made points to last_decision (AIHostOrders.EventWhy) and keeps, by its line,
    // which answer it came from and its words in full (AIOrderEvents: a report built later shows it by its own last_decision)
    private static void AddOrderEvent(HostOrder o, string why)
    {
        string line = $"호스트 지시 #{o.Id}을 {o.State}({AIHostOrders.EventWhy(o, why)})", full = $"호스트 지시 #{o.Id}을 {o.State}({why})";
        AddEvent(line, true);
        if (_events.Count > 0 && ReferenceEquals(_events[_events.Count - 1], line)) AIOrderEvents.Note(line, o.NoteReport, full);
    }
}
