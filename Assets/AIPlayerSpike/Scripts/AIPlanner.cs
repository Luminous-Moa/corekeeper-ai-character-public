// AIPlanner — the upper LLM (subscription CLI through the local ai-bridge) sets the next goal; the decisions model
// (DecisionsSettings.provider) still picks every action. One planner state per AI character (AIAgents.cs); the bridge picks the member's CLI. Design: work/2026-11/2026-11-04-위쪽LLM-구독CLI-설계.md;
// report: work/2026-11/2026-11-04-위쪽LLM-첫단계.md (session 코어키퍼-AI-캐릭터).
//
// - Auto (the upper LLM picks goals by itself) is on once a join has settled (AIPlanner.JoinStart.cs; not with
//   AIPlayers/joinstart.off) and after "/ai goal 알아서"; "/ai stop" or "/ai goal 없음" turns it off until the next join.
// - Watching (자연어 명령 2026-11-05, user decisions): the upper LLM is asked whenever auto is on OR a goal is running
//   (a host /ai goal or a goal from a mention included), and on every host mention whatever the mode. With neither a
//   goal nor auto there is no periodic look (not decided; left out). A goal ending is reported too (the goal was real).
// - Reports at: auto turned on, the host speaking to it (host_said: a chat line with its @mention or @모두; host_goal:
//   a /ai goal), goal done, goal stalled, nothing left to explore, back up after a down (also under a host goal now), a
//   fight that ended below half health or with a down (fight_end), and the periodic look every upperPeriodSeconds
//   (120 s; the clock restarts at every report sent and every answer) while watching (합의 3). One request at a
//   time; a waiting report is not replaced by a less urgent one (PlanInbox.Priority). While waiting, the current goal
//   keeps running (Decisions), or the member stands / self-defends.
// - The host's instruction is a priority the upper LLM may put off or give up by its own judgement (합의 2): the report
//   carries it (host_order) with its state, the answer may say "order": follow / defer / drop / done (with the reason
//   in say), and the change is logged (ORDER) and kept as an event. A host goal no longer blocks the upper LLM.
// - The answer is applied only if: it is for the last report and the current goal revision (a host /ai goal or
//   anything else that changed the goal makes it stale), younger than 180 s, a known goal kind, a gather item from
//   the report's list, count 1..30, follow only with the host in the world. Then AIBrain.SetGoal(…, "llm:<member>#n").
//   keep = go on with the current goal / plan; hold = put the current goal / plan down and stand, still watched (the
//   host's instruction stays as put off, 검수 B1) — every hold keeps the 2-minute look going until the next set or /ai
//   stop, on purpose (재검수 R4, user decision 3d). A hold that declines (order defer / drop) the host's new request
//   while a goal or plan runs only declines the request; that goal or plan goes on (재실기 N6, AIPlanRules.Hold). An answer to the host speaking is never lost: AIPlanRules.OnStale.
// - The host's instructions (AIHostOrders, 재검수 R1·R2·R3): the latest and up to two earlier open ones are in the report;
//   only the answer's "order" / "orders" fields change them; /ai stop closes the open ones as 멈춤 (AIPlanStop); a goal or
//   plan step that gets stuck leaves the instructions it carried open as 막힘 (실게임4 K2).
// - A plan (합의 3e): a set answer may give "plan" (up to upperPlanMaxSteps goal steps). Step 1 starts now; when a step
//   ends well (AIPlanRules.StepDone) the next one starts on the next tick without a call — except a smelt step that took
//   results no later step uses: the plan waits for one call (plan_step_unused, 재실기 N7, AIPlanRules.PauseAfterStep);
//   a failed step, or one that
//   cannot start, stops the rest and reports (the report's "plan" shows the running plan or the one that stopped). The
//   action model (Decisions) only ever sees the step running now. A step that cannot be taken when the answer comes
//   (an unknown item, a recipe of a station not placed) cuts the plan there instead of throwing the answer away
//   (실게임4 K1): the say and order are applied, the steps before it are set (none: the goal stays), the why goes in the
//   next report's last_answer_rejected, and a re-ask goes at once when nothing runs or the answer was for the host's request (실기 D3), once (AIPlanRules.PlanCut).
// - Failures: bridge not reachable -> told once, asked again after 2 min. timeout/spawn -> retry after 30/60/120 s
//   (3 per report, then again after 5 min). parse/check failed -> asked again once with the reason. limit/auth/login ->
//   told once, asked again after the bridge's retry_after_s (limit) or 10 min. Auto stays on through all of these;
//   meanwhile a member with no goal waits (free time was removed 2026-11-08).
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Networking;

[Serializable] public class PlanGoalJ { public string @do; public string item; public string mode, second; public int count; public string @where; public int keep = -1, slot = -1, max_count = -1, max_order = -1; }
[Serializable] public class PlanForJ { public int report; public int goal_rev; }
[Serializable] public class PlanAnswerJ { public string decision; public PlanForJ @for; public PlanGoalJ goal; public string say; public string why; public string order; public string problem; [NonSerialized] public Dictionary<int, string> orders; }

public static partial class AIPlanner
{
    // ---- per-character state (multi-AI): every field below lives in one State per AI character (AIAgent.Cur).
    private interface IEventOwner { List<string> Events { get; } }
    internal sealed class State : IEventOwner
    {
        internal readonly FailureReportBuffer Failures = new FailureReportBuffer();
        public bool Auto;
        public UnityWebRequest _req;
        public float _reqStart;
        // 기록쓰기분리 condition 2 (2026-11-13): a built report waits, unsent, until the record writer has written everything
        // posted before it was built (its goal end is in events.jsonl when the bridge reads it); _reqHeldAt: when it was built
        public bool _reqHeld; public long _reqNeed; public long _reqHeldAt;
        // 구현 2: the "report sent" line of a held report is written when it goes (not while it waits); the barrier of the
        // last report sent (the writes that failed for good between two reports are said with the later one)
        public string _reqSentLine, _reqSentBody; public long _reqSentNeed;
        public int _reqReport;
        public int _reqRev;
        public AIGoal _reqGoal;   // review 막음-1: the step (goal object) the in-flight report described; a step answer binds to it
        public AIGoal _pendingStop; public int _pendingStopReport;   // review 고칠 것-4: a step.stop held through a close fight
        public int _reqDowns;   // AIVitals.Downs when the report was sent (a down while waiting makes the answer stale)
        public string _reqTrigger = "";
        public int _reportId;
        public int _tries;
        public bool _askedAgain;
        public float _retryAt = -1f;
        public readonly PlanInbox Inbox = new PlanInbox();   // the report waiting to be sent (one, the latest wins; refactor S4)
        public string _lastGoalText = "";
        public float _lastGoalAt = -1f;   // 3차 실기 작은 것: when _lastGoalText was recorded (the report's goal.ago_s)
        public string _lastWhy = "";
        public string _lastSource = "";
        public float _lastGoalMinutes;
        public string _rejected;
        public string CompletionConflictScope;
        public readonly HashSet<string> ReportedCompletionConflicts = new HashSet<string>();
        private readonly List<string> _events = new List<string>();
        List<string> IEventOwner.Events => _events;
        internal IEnumerable<string> PendingEvents { get; }
        public State() { PendingEvents = _events.AsReadOnly(); }
        public float _holdUntil = -1f;
        // the upper LLM cannot answer for now (usage over the bridge's limit, login/auth, bridge down, three failures):
        // auto stays on, the report is sent again at _retryAt; meanwhile a member with no goal waits
        public string _down; public bool _downTold;
        public int _hpSeen = -1;
        public float _hpSince = -1f;
        public int Calls;
        public int Applied;
        public int Dropped;
        public int Failed;
        public readonly List<float> _lat = new List<float>();
        public readonly List<ObjectID> _gatherFood = new List<ObjectID>();   // food items offered in the last report's can_do.gather
        // 자연어 명령 (2026-11-05): the periodic look, the chat lines already reported, the last applied decision and the
        // host's instructions (AIHostOrders: the latest and the earlier open ones, 재검수 R3)
        public float _lastPlanAt = -1000f;
        public int _chatSeen;
        public string _lastDecision; public float _lastDecisionAt;
        public readonly AIHostOrders Orders = new AIHostOrders();
        public int FightCalls;   // fight_end reports (user decision 3)
        // 2026-11-08 장비 상태: gear_worn / gear_broken calls (Core/AIGearWear GearWatch), checked once a second; the alert words
        // go into the next report (gear_alert) once; a lost report gives them back (실기 D8, Core ReportAlert)
        public readonly GearWatch Gear = new GearWatch();
        public float _gearNextAt;
        public readonly ReportAlert GearAlert = new ReportAlert();
        public bool _gearDeferLogged;
        // 2026-11-08 자동 가공: smelt_ready calls (AISmelt.TakeReady), checked every 2 s; the words go into the next report once
        public float _smeltNextAt;
        public readonly ReportAlert SmeltAlert = new ReportAlert();
        // 첫채집 3 (2026-11-27): rare_find — a TellOnly find first seen (or broken on a dug way) waits here up to the bundle window,
        // then goes to the next report in find_alert once (a lost report gives it back, as gear_alert)
        public readonly ReportAlert FindAlert = new ReportAlert();
        public readonly List<string> _findQ = new List<string>(), _findSayQ = new List<string>();
        public readonly AIFindTellKeys _findKeys = new AIFindTellKeys();   // 검수 중요 3: the first-seen finds on their way (told when sent for sure)
        public float _findFirstAt = -1f;
        public bool _findWaitLogged;
        public float _findHoldSince = -1f;   // 실기 결함 후보 2: since when the words wait for a report while nobody watches (-1: not)
        // 2026-11-11 기억 연결: the "about" keys of the answer being handled now (null outside Apply and when it gave none): they
        // go with its say, its plan_result and — only while the answer's own order handling runs (_orderAbout) — the order
        // events it makes. An instruction the game changes (/ai stop, a goal's end, a replaced plan) carries none.
        public List<string> _ansAbout, _orderAbout;
        public bool _ansTaken;   // 실기 D8: the answer being handled now was taken (applied); otherwise its report's alerts go back
        public bool _thinkTold;  // 실기 D14: the '생각하는 중' line was shown for the request on the way
        // 검수 반영·계획 (2026-11-05, 4-검수반영·계획.md)
        public readonly AIPlanQueue Plan = new AIPlanQueue();   // the steps of the last set answer (합의 3e)
        public readonly AIExtraGoalList Extra = new AIExtraGoalList();   // the upper LLM's secondary goals (2026-11-08 목표계층); not saved across restarts, like the plan
        // 실기 D7: the upper LLM's avoid zones; kept per character and world on disk like the valuable kinds (AvoidPath)
        public readonly AIAvoidList Avoid = new AIAvoidList();
        public string AvoidWorld;       // the world Avoid was loaded for (null: not loaded yet)
        public bool _planNext;          // a step ended well: start the next one on the next tick (no call)
        public bool _startCurrent;      // 시한 잠금(AIDetonate): a received set's step 1 starts on a later tick, once the lock is gone
        public float _pausedAt; public int _pauseReport;   // 재실기 N7: the plan waits (Plan.Paused) since; the report sent for it (0: not yet)
        public bool HeldWatch;          // after a hold answer: still watched until the next set or /ai stop (B1, R4 on purpose)
        public int HostOrderSeq;        // +1 for every new host instruction (mention or /ai goal)
        public readonly AIJoinEnd.JoinMark Join = new AIJoinEnd.JoinMark();   // 접속 끝 지시 처리 (2026-11-15): this join reached Walking (MarkJoined); the first Reset takes it (session_end once)
        public readonly AIJoinStart.Mark JoinStart = new AIJoinStart.Mark();   // this join's start on its own is owed (AIPlanner.JoinStart.cs)
        public int _reqOrderSeq;        // HostOrderSeq when the report on the way was sent (F1)
        public int _reqChatSeenBefore;  // _chatSeen before the report on the way (put back when a host report goes again, B2)
        public bool _hostAskedAgain;    // a stale answer to the host was asked again once (B2)
        public int _hostTries;          // failed sends of the host's latest words (F2)
        public int _downsTold;          // AIVitals.Downs when a down was last told (back_up or fight_end, F4)
        public string PlanTrigger;      // 사용자 플레이 3 G 검수 반영 2: the trigger of the report whose answer set the plan (host_said / host_goal: the host asked again)
        public string _reqPlanSource;   // the plan running when the report on the way was sent (실게임2 N1), or null
        // 실게임3 M1: a plan that ended while a report about it was on the way owes its plan_done / goal_done call
        public string _owedPlanTrigger; // the owed call's trigger, or null
        public string _planEndedSource; // the source of that plan (the answer on the way is checked against it)
        public string _ansEnded, _ansOwed; public bool _ansOwedHandled;   // the same, for the answer being handled now
        // 실행층 정비 ① P3 (Core/AIPlanSalvage, only with AITestSwitches.CraftScript): the stop that waits until the gives
        // first are done (its trigger, event, the instruction note, the failed step for the report's last goal), and the
        // give goal running now with when it started
        public string _salvTrigger, _salvEvent, _salvOrderNote, _salvGoalText, _salvGoalWhy;
        public AIGoal _salvGoal; public float _salvAt, _salvStopAt, _salvUnseenAt = -1f;   // _salvUnseenAt: the recipient out of view since (-1: in view)
        public readonly HashSet<PlanStep> _salvNotMade = new HashSet<PlanStep>();   // K1 실기 결함 1: the gives the give-first kept as not made by this plan (the idle work leaves them too)
        // 실행층 정비 ① 커밋 6 (design 4장): the idle work while the answer to a stop is awaited (no goal; AIBrain picks it)
        public readonly IdleWorkState Idle = new IdleWorkState();
        // 실행층 정비 ① 커밋 7 (design 5-6): the steps a set answer left out (the report's plan_dropped) and the step a stop by the
        // give-first path (P3) left last (O case 3)
        public readonly PlanDroppedNote PlanDrop = new PlanDroppedNote();
        public PlanStep _p3StoppedAt;
        // 실행층 정비 ① 커밋 8 (5-7 2) → 제작 Celeris K1 (AIPlanner.CraftAsk.cs): the next look at the take's wait, and K1 at the take
        public float _smeltWaitAt;
        public readonly K1State K1 = new K1State();
        // 제련 겹침 (AIPlanner.SmeltOverlap.cs, Core/AISmeltDefer.cs): this member's smelt batches (kept over plans and K1 resets: only Reset
        // clears them, M7c), the batch a take is being deferred for (OnGoalEnded's done branch reads it, 4-3 동작 3), the next 2 s look
        public readonly SmeltBatchBook Batches = new SmeltBatchBook();
        public string _deferEnd;
        public float _batchAt;
        // 제련 겹침 셈 (smeltoverlap.on): the next 2 s look, when my row was put, my plan's mark at it, the others' rows as last seen (and
        // before that), the P1 walk's put shortages of the plan and step it was walked for
        public float _ovAt; public double _ovPubAt; public string _ovSig, _ovOthers, _ovOthersBefore, _ovShortSig;
        public Dictionary<int, (int shortBy, int per, string station)> _ovShort;
        // 제련 겹침 호출 (K-4): the smelt_overlap words for the next report (once, as gear_alert / smelt_alert), the calls made (300 s window),
        // the batches the waiting call is for and when it was queued, the put steps of the running plan that ended done (G2)
        public readonly ReportAlert OverlapAlert = new ReportAlert();
        public readonly List<double> _ovCalls = new List<double>();
        public readonly OverlapQueue _ovKeys = new OverlapQueue();   // 검수 중2: the batch keys of the words (each one's call-again head), as OverlapAlert keeps the words
        public readonly List<SmeltPutCredit> _putCredits = new List<SmeltPutCredit>();
        public readonly K1Cache _k1Cache = new K1Cache();   // 검수 G3: the later steps and order checks of the same take, plan and bag
        public readonly K1Ways _k1Ways = new K1Ways();      // K1 채집 어림: the later ore gathers' remembered-way reads (one plan per K1 tick)
        // 제작 K3 손 규칙 (AIPlanner.CraftK3.cs, Core/AICraftK3.cs): the decision waiting for its way read, the gather step put in, the gathers per blocked step
        public readonly K3State K3 = new K3State();
        public readonly PlanRecipeSeen _recipeSeen = new PlanRecipeSeen();   // K3 실기 결함 2: the real recipes read at named stations (the walk away from them)
        // 실행층 정비 ① 커밋 5 (5-3 · 5-4 · 4-3): the steps C5 ran for (by reference), the raw materials the last walk lacked (the
        // idle work's ores first) and the blocks seen (the repeat words)
        public readonly HashSet<PlanStep> _c5Used = new HashSet<PlanStep>();
        public readonly HashSet<string> _lastShortRaw = new HashSet<string>(StringComparer.Ordinal);
        public readonly BlockRepeat _blockRepeat = new BlockRepeat();
        // 공용생활 (AIPlanner.Share.cs): the steps the deposit / T2 tidy was looked at before (once per step object, G5), the
        // share walk to publish again (PublishWalk: after Fill, an insert, a step start, the running step's progress — 검수 impl-1 A4),
        // and the empty takes R5 looked at again (once per step object)
        public readonly HashSet<PlanStep> _shareBefore = new HashSet<PlanStep>();
        public readonly HashSet<PlanStep> _shareBeforeFirst = new HashSet<PlanStep>();   // 제작 K1 (공용 5-2): the steps done first the deposit was looked at before (once each)
        public string _blockNone;   // crossfill X7: the plan the "no fill block in the chests" fact was said for (once a plan)
        public bool _shareWalkDirty, _shareWalkFailed, _shareTeam; public string _shareWalkSig = "", _shareWalkLine = "", _shareWalkErr; public long _shareWalkProg = long.MinValue; public float _shareWalkAt = -100f;
        public readonly HashSet<PlanStep> _emptyUsed = new HashSet<PlanStep>(), _emptyConsumer = new HashSet<PlanStep>();   // K1: R5 once per take and once per consumer step
        public readonly HashSet<string> _noRouteSaid = new HashSet<string>(StringComparer.Ordinal);   // 실기 craftbase-1 s7: the no-way chest words said in this plan
        public readonly HashSet<PlanStep> _depFirstUsed = new HashSet<PlanStep>(); public float _depFirstAt = -100f;   // impl-6 B-2: the deposit-first hook once per step, looked at every 2 s at most
        // 안 쓰는 물건 정리 (design.md 2-9 · 7-1-1): set and read only while chest sorting is active (the W check list captures them only then).
        // HostHeld: the host's words were answered by standing (a Stop hold, or keep / ask while nothing ran) — the 정리 전용 대기 does not
        // walk until a movement really starts (set, /ai goal, a real goal, the idle work, /ai stop, a reset)
        public bool HostHeld;
        public readonly TidyWaitState TidyWait = new TidyWaitState();   // ⑥ 정리 전용 대기 (X2)
        public readonly AIBagStash BagStash = new AIBagStash();         // the LLM's stash, the foretold defaults, the report marks (X1 · X2b)
        public readonly AIUnusedAsked UnusedAsked = new AIUnusedAsked(); // 묶음 ② X6: the u numbers a report carried, the gear lines' signature, the answer's gear held to its end
    }
    private static State StateOf(AIAgent a) => a.Get<State>(AISlot.Planner);
    private static State S => StateOf(AIAgent.Cur);
    internal static State Cur => S;   // AIPlanReport reads the report state through this
    // Only the planner can obtain the writable list. Cur exposes its read-only view.
    private static List<string> _events => ((IEventOwner)S).Events;

    // Puts a report into a NAMED character's inbox; safe outside a character scope (it does not use AIAgent.Cur).
    // The planner sends it from that character's tick like any waiting report. Nothing calls it yet (feature work 3).
    public static void Post(AIAgent owner, PlanTrigger t) => StateOf(owner).Inbox.Put(t);

    public const string BridgeUrl = "http://127.0.0.1:8331";
    // The world's recent talk (host mentions and every member's say), shared by all characters (AIChatLog).
    public static readonly AIChatLog Chat = new AIChatLog();
    private static float Period => AIBrain.Settings().upperPeriodSeconds;
    // Asked now: auto is on, a goal is running (no goal is not a goal), a plan step is about to start, or a hold put a
    // goal or the host's instruction down (asked again later, 검수 B1). AIPlanRules.Watching.
    // 사용자 플레이 3 A: the ① idle work (a stopped plan's answer awaited, craftscript on) is watched too — with auto off it now
    // runs, and a keep answer to the stop leaves it going: the periodic look asks again, as for a plan (검수 반영 13's worry)
    private static bool Watching => AIPlanRules.Watching(Auto, AIBrain.Goal.IsReal, S._planNext || S.Plan.Paused != null, S.HeldWatch, S.Idle.Active);
    public static bool IsWatching => Watching;
    public static bool Auto { get => S.Auto; set => S.Auto = value; }
    private static UnityWebRequest _req { get => S._req; set => S._req = value; }
    public static bool OnTheWay => _req != null;   // 3-지연.md: a report on the way (frame profiler)
    private static float _reqStart { get => S._reqStart; set => S._reqStart = value; }
    private static int _reqReport { get => S._reqReport; set => S._reqReport = value; }
    private static int _reqRev { get => S._reqRev; set => S._reqRev = value; }
    private static int _reqDowns { get => S._reqDowns; set => S._reqDowns = value; }
    private static string _reqTrigger { get => S._reqTrigger; set => S._reqTrigger = value; }
    private static int _reportId { get => S._reportId; set => S._reportId = value; }
    private static int _tries { get => S._tries; set => S._tries = value; }               // per report (timeouts/spawn)
    private static bool _askedAgain { get => S._askedAgain; set => S._askedAgain = value; }         // one re-ask for parse/check failures
    private static float _retryAt { get => S._retryAt; set => S._retryAt = value; }
    private static string _pendingTrigger { get => S.Inbox.HasPending ? S.Inbox.Pending.Kind : null; set { if (value == null) S.Inbox.Clear(); else S.Inbox.Put(new PlanTrigger(value)); } }   // a report to send when the retry time comes
    private static string _lastGoalText { get => S._lastGoalText; set => S._lastGoalText = value; }
    private static string _lastWhy { get => S._lastWhy; set => S._lastWhy = value; }
    private static string _lastSource { get => S._lastSource; set => S._lastSource = value; }
    private static float _lastGoalMinutes { get => S._lastGoalMinutes; set => S._lastGoalMinutes = value; }
    private static string _rejected { get => S._rejected; set => S._rejected = value; }
    private static float _holdUntil { get => S._holdUntil; set => S._holdUntil = value; }
    public static int Calls { get => S.Calls; set => S.Calls = value; }
    public static int Applied { get => S.Applied; set => S.Applied = value; }
    public static int Dropped { get => S.Dropped; set => S.Dropped = value; }
    public static int Failed { get => S.Failed; set => S.Failed = value; }
    private static List<float> _lat => S._lat;
    private static UnityWebRequest _health;

    // why: why the join ended (AIPlayerSpikeMod.ResetState: DisposeThinWorld's reason, /ai on, /ai off …).
    // 접속 끝 지시 처리 (2026-11-15, Core/AIJoinEnd; design 2판 0절·2절): first, every open host instruction closes as 접속끝 (an
    // ORDER line and an order event each: src game, trigger session_end); then the experience reset ends the open run and,
    // for a join that reached Walking, writes session_end. The joined mark goes off here whatever OnReset does, so a
    // second Reset of the same leave (two or three per leave) writes nothing again. 검수 권고 1 (HEAD 결정 3): the closing
    // runs inside AIJoinEnd.ResetStep's try — an exception there is one Player.log line and never skips the rest below.
    public static void Reset(string why = "reset")
    {
        bool joined = AIJoinEnd.ResetStep(S.Orders, S.Join, why, Time.realtimeSinceStartup, OnOrderClosedAtEnd,
            e => AIPlayerSpikeMod.LogError("PLANNER: closing the open host instructions at the join's end failed", e), out var closedIds);
        AIExperience.OnReset(why, _reportId, closedIds, joined);
        if (_req != null) { try { _req.Abort(); _req.Dispose(); } catch { } _req = null; }
        Auto = false; S.JoinStart.Clear(); _pendingTrigger = null; _retryAt = -1f; _events.Clear(); _rejected = null; _holdUntil = -1f; S._down = null; S._downTold = false;
        S._lastPlanAt = -1000f; S._lastDecision = null; S.Orders.Clear();
        S.Plan.Clear(); S.Plan.TakeSalvageLeft(); S._salvGoal = null; S.Idle.Stop("초기화"); S.PlanDrop.Clear(); S._p3StoppedAt = null; S._c5Used.Clear(); S._lastShortRaw.Clear(); S._blockRepeat.Clear(); S._shareBefore.Clear(); S._shareBeforeFirst.Clear(); S._emptyUsed.Clear(); S._emptyConsumer.Clear(); S._noRouteSaid.Clear(); S._depFirstUsed.Clear(); S._shareWalkSig = ""; S.Plan.ForgetStopped(); S._planNext = false; S._startCurrent = false; S.HeldWatch = false; S.Extra.Clear(); S._reqGoal = null; S._pendingStop = null; S.K3.Clear(); S._salvNotMade.Clear(); S._k1Ways.Clear(); S._recipeSeen.Clear();
        S._hostAskedAgain = false; S._hostTries = 0; S._downsTold = AIVitals.Downs;
        S._owedPlanTrigger = null; S._planEndedSource = null; S._ansEnded = null; S._ansOwed = null; S._ansOwedHandled = false; S._ansAbout = null; S._orderAbout = null;
        S.GearAlert.Clear(); S.SmeltAlert.Clear();
        FindReset();   // 첫채집 검수 중요 2: the rare find words and keys go with the world (those not told stay owed in it)
        S.Failures.Clear();
        if (AITestSwitches.ChestSortActive)
        {
            HostHeldRelease("reset");
            TidyWaitClose("초기화");
            S.BagStash.Clear();
            S.UnusedAsked.Clear();
        }
        S.Plan.RouteForget();   // 상자분류정리 K5 (review-k5b M3): the store lines waiting go with the world (empty while off)
        S.Batches.Clear(); S._deferEnd = null;   // 제련 겹침: the smelt batches (and what was deferred) end with the world only
        S.OverlapAlert.Clear(); S._ovCalls.Clear(); S._ovKeys.Clear(); S._putCredits.Clear();
        SmeltBoard.Remove(AIAgent.Cur.Name); S._ovSig = null; S._ovOthers = null; S._ovOthersBefore = null; S._ovShortSig = null; S._ovShort = null; S._ovPubAt = 0;   // 제련 겹침 셈: my row off the board
    }

    // ---- secondary goals (2026-11-08 목표계층; Core/AIExtraGoals)
    // The answer's "extra": replaces the list (null = unchanged, empty = clear). Unknown items and non-positive counts are
    // left out by name (next report: last_answer_rejected and an event). No cap on the number or on the counts.
    private static void ApplyExtra(List<ExtraGoal> extra)
    {
        if (extra == null) return;
        var ok = AIExtraGoalList.Valid(extra, item => AIGoals.TryItemPublic(item, out ObjectID id, out _) ? id.ToString() : null, out string dropped);   // review 작은 것 1
        // review 작은 것 3: a list whose every entry was bad does not clear the goals (the same rule as the bridge)
        if (extra.Count > 0 && ok.Count == 0) { NoteRejected("extra의 모든 항목이 잘못되어 보조 목표를 바꾸지 않음: " + dropped); AddEvent("보조 목표 변경 안 함(모든 항목 잘못됨): " + dropped, true); return; }
        string changed = S.Extra.Replace(ok);
        if (changed != "") { AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} extra goals {changed}"); AddEvent("보조 목표: " + (S.Extra.Count == 0 ? "없음" : S.Extra.Text()), true); }
        if (dropped != "") { NoteRejected("extra에서 뺀 항목(모르는 품목·양의 정수가 아닌 count·중복): " + dropped); AddEvent("보조 목표에서 뺀 항목: " + dropped, true); }
    }

    // ---- avoid zones (실기 D7, 2026-11-09 user decision; Core/AIAvoidZones)
    // Where this character's avoid zones are kept for the world now (installed by the runtime; null: not kept on disk).
    public static Func<string> AvoidPath = () => null;
    private static long UnixNow => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    // The list for the world now (loaded from disk when the world changed). No automatic expiry.
    private static AIAvoidList AvoidSync()
    {
        var s = S;
        string world = AIPlayerSpikeMod.WorldId ?? "";
        if (s.AvoidWorld == world) return s.Avoid;
        s.AvoidWorld = world; s.Avoid.Clear();
        try
        {
            string path = AvoidPath();
            if (!string.IsNullOrEmpty(path)) AIRecords.Writer.WaitPath(path, 5000);   // mainfile B2: a save of this file still queued is on disk first (no wait when none)
            if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
            {
                if (AvoidStore.TryRead(System.IO.File.ReadAllText(path), out var zones)) s.Avoid.Load(zones);
                else AIPlayerSpikeMod.Log("PLANNER: avoid-zone file unreadable, no zones: " + path);
            }
        }
        catch (Exception e) { s.Avoid.Clear(); AIPlayerSpikeMod.Log("PLANNER: avoid-zone file not read (" + e.GetType().Name + "), no zones"); }
        return s.Avoid;
    }

    private static void SaveAvoid(AIAvoidList list)
    {
        try
        {
            // mainfile (2026-11-16, 주스레드-파일작업 sweep.md B2): written on the record writer thread (path.tmp, then File.Replace;
            // moved in when there is none; the folder made there): the main thread only builds the text. A write that still
            // fails after its retries is the writer's RECWRITE line (at Pump); the list in memory stays as it is.
            string path = AvoidPath(); if (string.IsNullOrEmpty(path)) return;
            AIRecords.Writer.Replace(path, AvoidStore.Write(list.Zones), AIRecordWriter.Utf8);
        }
        catch (Exception e) { AIPlayerSpikeMod.Log("PLANNER: avoid-zone file not saved (" + e.GetType().Name + ")"); }
    }

    // The answer's "avoid": replaces the list (null = unchanged, empty = clear). Bad entries are left out by name (next
    // report: last_answer_rejected and an event); a list whose every entry was bad leaves the zones as they are.
    private static void ApplyAvoid(List<AvoidInput> avoid)
    {
        if (avoid == null) return;
        var ok = AIAvoidList.Valid(avoid, out string dropped);
        if (avoid.Count > 0 && ok.Count == 0) { NoteRejected("avoid의 모든 항목이 잘못되어 피할 곳을 바꾸지 않음: " + dropped); AddEvent("피할 곳 변경 안 함(모든 항목 잘못됨): " + dropped, true); return; }
        var list = AvoidSync();
        var before = new List<AvoidZone>(list.Zones); long now = UnixNow;   // 기록 쪽 엮기 M2 L8: the zones before, for the avoid_set / avoid_clear events
        string changed = list.Replace(ok, now);
        if (changed != "") { SaveAvoid(list); AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} avoid zones {changed}"); AddEvent("피할 곳: " + (list.Count == 0 ? "없음" : list.Text()), true); }
        if (changed != "")
        {
            var changes = AvoidChange.Diff(before, new List<AvoidZone>(list.Zones));
            AIExperience.AvoidChanged(changes, list.Count, _reqReport, now);   // never throws
            if (AIMemSql.On) AIMemSql.AvoidChanged(changes);   // 기억 SQLite B11 R5 (on unless AIPlayers/memsql.off): a zone set at a named place gets its tile in the database too (events.jsonl as it is); never throws
        }
        if (dropped != "") { NoteRejected("avoid에서 뺀 항목: " + dropped); AddEvent("피할 곳에서 뺀 항목: " + dropped, true); }
    }

    // 제작쪽 실기결함 2 (사용자 결정 2026-11-13, "전초기지 설정같은거 자연어로도 가능하지?"): the answer's "base" — the world's
    // base actions the host asked for in words (move_main · add_outpost · remove_outpost, AIWorldBaseRules). Applied only
    // while this answer follows or ends that host instruction (from); otherwise none is — the AI never sets a base by itself —
    // and the next report says why. Recorded by "호스트" (AIBase.ChangeWorldBase). at: the host's tile by default, here, a
    // name (the host or a member in the world), core, a tile or a place identifier with a tile. An outpost is removed only
    // within AIBase.StandRadius of at, and one host line removes outposts through one member only (several members answer
    // the same @모두 line). 검수 1 B3: one host instruction changes the bases once, whichever member answers it, and only an
    // instruction whose words are about a base (AIWorldBaseRules.Gate).
    private static readonly HashSet<string> _baseOrdersApplied = new HashSet<string>();
    private static void ApplyBase(World server, Entity player, List<BaseInput> acts, HostOrder from)
    {
        if (acts == null || acts.Count == 0) return;
        string gate = AIWorldBaseRules.Gate(from, _baseOrdersApplied);
        if (gate != null)
        {
            AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} base actions NOT applied ({acts.Count}): {gate}");
            NoteRejected(gate); AddEvent("기지 안 바꿈: " + gate, true);
            return;
        }
        bool tried = false;
        foreach (var b in acts)
        {
            string act = (b.Do ?? "").Trim().ToLowerInvariant();
            string head = $"base {(act == "" ? "(do 없음)" : act)} at {(string.IsNullOrEmpty(b.At) ? "host" : b.At)}";
            if (!AIWorldBaseRules.IsAction(act)) { NoteRejected($"{head}: 모르는 기지 행동(move_main·add_outpost·remove_outpost)"); continue; }
            if (!AIWorldBaseRules.ParseAt(b.At, out var at, out string err)) { NoteRejected($"{head}: {err}"); continue; }
            if (!ResolveBaseAt(server, player, at, from, out int2 tile, out string where)) { NoteRejected($"{head}: {where}"); continue; }
            tried = true;
            string done = AIBase.ChangeWorldBase(server, player, act, tile, act == AIWorldBaseRules.MoveMain && at.Kind == "core", AIBase.StandRadius,
                $"report #{_reqReport} for host instruction #{from.Id} '{Trim(from.Text, 60)}', at {where}", out string why);
            if (done == null) { AddEvent($"기지 그대로({act}, {where}): {why}", true); continue; }
            AddEvent($"기지 바꿈(호스트 지시 #{from.Id}): {done} — {AIBase.WorldBasesText}", true);
        }
        if (tried) _baseOrdersApplied.Add(AIWorldBaseRules.OrderKey(from));   // 검수 1 B3: that instruction has had its base change
    }
    // 제작쪽 검수 1 S2: the host's tile when an instruction comes (a base action's default / "여기" uses it)
    private static HostOrder HostTileNow(World server, Entity player, HostOrder o)
    {
        try { if (server != null && AIBody.HostEntity(server) != Entity.Null) { var t = AIBody.TileOf(AIBody.HostPosition(server, player)); o.HasHostTile = true; o.HostX = t.x; o.HostY = t.y; } }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: host tile of an instruction failed", e); }
        return o;
    }
    private static bool ResolveBaseAt(World server, Entity player, BaseAt at, out int2 tile, out string where) => ResolveBaseAt(server, player, at, null, out tile, out where);
    private static bool ResolveBaseAt(World server, Entity player, BaseAt at, HostOrder from, out int2 tile, out string where)
    {
        tile = int2.zero;
        string kind = at.Kind;
        if (kind == "name" && AIBody.HostName() is string hn && hn != "" && string.Equals(hn, at.Name, StringComparison.OrdinalIgnoreCase)) kind = "host";
        switch (kind)
        {
            case "host":
                if (from != null && from.HasHostTile) { tile = new int2(from.HostX, from.HostY); where = $"호스트가 지시 #{from.Id}를 말할 때 선 자리 ({tile.x},{tile.y})"; return true; }   // 검수 1 S2
                if (AIBody.HostEntity(server) == Entity.Null) { where = "호스트가 월드에 없음"; return false; }
                tile = AIBody.TileOf(AIBody.HostPosition(server, player)); where = $"호스트 자리 ({tile.x},{tile.y}, 지시 때 자리 기록 없음)"; return true;
            case "me":
                tile = AIBody.TileOf(AIBody.Pos(server, player)); where = $"{AIAgent.Cur.Name} 자리 ({tile.x},{tile.y})"; return true;
            case "core":
                where = "코어 구역 귀환 지점 (0,0)"; return true;
            case "tile":
                tile = new int2(at.X, at.Y); where = $"({at.X},{at.Y})"; return true;
        }
        var a = AIAgent.Find(at.Name);
        if (a != null && AIPlayerSpikeMod.IsJoined(a))
        {
            tile = AIBody.TileOf(AIBody.Pos(server, AIPlayerSpikeMod.ServerPlayerOf(a))); where = $"{a.Name} 자리 ({tile.x},{tile.y})"; return true;
        }
        where = $"'{at.Name}' — 월드에 있는 호스트나 멤버의 이름이 아님";
        return false;
    }

    // For the field rule (AIBrain): the zones now.
    public static IReadOnlyList<AvoidZone> AvoidZonesNow() => AvoidSync().Zones;
    // 기억 SQLite B6 W12: the list was read for this world already (AvoidSync loads it on its first use; the attach snapshot
    // waits for that and never reads the file earlier itself)
    internal static bool AvoidLoadedFor(string world) => world != null && S.AvoidWorld == world;

    // The report's "avoid" (every report, with how long ago each zone was set).
    public static string AvoidReportJson(Func<string, string> esc) => AvoidSync().ReportJson(UnixNow, esc);

    // The bag count of an item by its ObjectID name (0 when unknown).
    private static int BagCount(Dictionary<ObjectID, int> bag, string item)
        => AIGoals.TryItemPublic(item, out ObjectID id, out _) && bag.TryGetValue(id, out int n) ? n : 0;

    // For the candidate builder (stage 2): the current character's secondary goals with the bag now. Have = the item's
    // count in the whole carried slot buffer (AIBody.InventoryCounts: main inventory, worn gear and the slots past the main
    // inventory — like the gather goal's count, not the 가방 line's main inventory); Filled = reached once, kept until the
    // list changes.
    public static List<ExtraGoalView> ExtraGoalsNow(World server, Entity player)
    {
        if (S.Extra.Count == 0) return new List<ExtraGoalView>();
        var bag = AIBody.InventoryCounts(server, player);
        return S.Extra.View(item => BagCount(bag, item));
    }

    // The report's "extra" (have: the whole carried slot buffer, as ExtraGoalsNow).
    public static string ExtraReportJson(World server, Entity player, Func<string, string> esc)
    {
        var bag = S.Extra.Count == 0 ? null : AIBody.InventoryCounts(server, player);
        return S.Extra.ReportJson(item => bag == null ? 0 : BagCount(bag, item), esc);
    }

    public static string StatusText()
    {
        var l = new List<float>(_lat); l.Sort();
        string med = l.Count > 0 ? $"{l[l.Count / 2]:F1}초" : "-";
        float now = Time.realtimeSinceStartup;
        string mode = Auto ? "켬(알아서)" : Watching ? "지켜보는 중(목표·계획·미룬 지시)" : "끔";
        string down = S._down != null ? $"(지금 쓸 수 없음: {S._down}, {math.max(0f, _retryAt - now):F0}초 뒤 다시 물음)" : "";
        string pend = _pendingTrigger != null ? $", 보류 보고 {_pendingTrigger}({math.max(0f, _retryAt - now):F0}초 뒤)" : "";
        string plan = S.Plan.Active ? $", 계획 {S.Plan.Index + 1}/{S.Plan.Count}단계" : "";
        return $"위쪽 LLM {mode}{down}(호출 {Calls}, 적용 {Applied}, 버림 {Dropped}, 실패 {Failed}, 지연 중앙값 {med}{(_req != null ? ", 답 기다리는 중" : "")}{pend}{plan})";
    }

    private static void Down(float now, string why, float retryIn, string trigger)
    {
        bool first = S._down == null;
        S._down = why; _retryAt = now + retryIn;
        if (KeepForRetry(trigger ?? "retry", why)) _pendingTrigger = trigger ?? "retry";
        AIPlayerSpikeMod.Log($"PLANNER: upper LLM unavailable ({why}); auto stays on, asking again in {retryIn:F0}s");
        if (!S._downTold || first) { S._downTold = true; AIPlayerSpikeMod.Reply($"[{AIAgent.Cur.Name}] 위쪽 LLM을 지금 쓸 수 없음({Trim(why, 80)}). {retryIn / 60f:F0}분 뒤 다시 묻습니다. 그동안 목표가 없으면 제자리에서 기다립니다.", ChatKind.Error); }
    }

    // A failed report goes again only while watching, or the host's words up to AIPlanRules.HostTries sends (검수 F2):
    // with no goal, no plan and auto off a failing CLI no longer loops. The host's line is put back as new (B2).
    private static bool KeepForRetry(string trigger, string why)
    {
        bool host = AIPlanRules.IsHostTrigger(trigger);
        if (host) { S._hostTries++; S._chatSeen = S._reqChatSeenBefore; }
        if (AIPlanRules.MayRetry(Watching, trigger, S._hostTries)) return true;
        AIPlayerSpikeMod.Log($"PLANNER: report '{trigger}' not sent again (not watching{(host ? $", host words tried {S._hostTries}" : "")}): {why}");
        if (host) AIPlayerSpikeMod.Reply($"[{AIAgent.Cur.Name}] 호스트 말에 답하지 못했습니다({Trim(why, 80)}). 다시 말해 주세요.", ChatKind.Error);
        return false;
    }

    // A host instruction changed state (합의 2; AIHostOrders): logged (ORDER), an event for the next report whatever the
    // mode (재검수 R5) and an "order" event in the experience record (검수 작은 지적 4).
    private static void OnOrderChanged(HostOrder o, string was, string why)
    {
        float now = Time.realtimeSinceStartup;
        AIPlayerSpikeMod.Log($"ORDER {AIAgent.Cur.Name}: host instruction #{o.Id} '{Trim(o.Text, 100)}' {was} -> {o.State} (report #{_reqReport}, {now - o.At:F0}s after it was given): {Trim(why, 160)}");
        if (o.State == "미룸" || o.State == "막힘" || o.State == "포기" || o.State == "멈춤" || o.State == "밀려남") AddEvent($"호스트 지시 #{o.Id}을 {o.State}({Trim(why, 60)})", true);
        AIExperience.Order(o.Text, was, o.State, why, _reqReport, _reqTrigger, S._orderAbout);
    }

    // 접속 끝 지시 처리 (2026-11-15): one instruction closed as 접속끝 at the join's end (Reset). The ORDER line as OnOrderChanged
    // writes it, no AddEvent (the event list is cleared next), and the order event with src game, trigger session_end and
    // the extra fields (id, the note of the state it was in, ago_s, last_report). Only the recorder this join holds.
    private static void OnOrderClosedAtEnd(HostOrder o, AIJoinEnd.Closed c)
    {
        AIPlayerSpikeMod.Log($"ORDER {AIAgent.Cur.Name}: host instruction #{o.Id} '{Trim(o.Text, 100)}' {c.Was} -> {o.State} (report #{_reqReport}, {c.AgoS:F0}s after it was given): {Trim(c.Why, 160)}");
        if (AIJoinEnd.ShouldRecord()) AIExperience.Order(o.Text, c.Was, o.State, c.Why, _reqReport, AIJoinEnd.Trigger, null, "game", AIJoinEnd.CloseExtra(c, _reportId), noLoad: true);
    }

    // 접속 끝 지시 처리: this join reached Walking (AIPlayerSpikeMod, as the stage becomes Walking); Reset writes session_end for it
    public static void MarkJoined() => S.Join.Set();

    private static void SetOrder(HostOrder o, string st, string note, string why) => AIHostOrders.Change(o, st, Trim(note, 120), why, OnOrderChanged);

    // 실기 D13: the host said an open request again and the repeat took its place: the plan steps and the goal bound to the
    // earlier one's explicit limit (max_order) and the limits themselves follow the repeat's id.
    private static void OnOrderReplaced(HostOrder was, HostOrder now)
    {
        S.Plan.RenameOrder(was.Id, now.Id);
        var g = AIGoals.Goal;
        if (g != null && g.maxOrder == was.Id) g.maxOrder = now.Id;
        try { AIExpedition.OrderRenamed(was.Id, now.Id); } catch (Exception e) { AIPlayerSpikeMod.LogError("planner: order rename failed", e); }
        AIPlayerSpikeMod.Log($"ORDER {AIAgent.Cur.Name}: host instruction #{was.Id} said again as #{now.Id}: #{now.Id} takes its place ({now.State}{(now.Source != null ? $", carried by {now.Source}" : "")})");
    }

    // force: the planner's own events (plan, instructions, /ai stop) go into the next report whatever the mode (재검수 R5)
    public static void AddEvent(string e, bool force = false)
    {
        if (!AIPlanRules.EventKept(Watching, force)) return;
        // Distinct observations remain intact; similar prefixes do not erase their details.
        _events.Add(e);
        // Preserve every unreported event until it is reported.
    }

    internal static void AddExecutionObservation(string observation) => AddEvent(AIPlanRules.ExecutionObservation(observation));

    // Keep the legacy match on the report text, including a skill name quoted within an observation.
    internal static int CancelPendingSkillObservations(string skillName)
        => AIPlanRules.CancelSkillObservations(_events, skillName);

    public static void Enable(World server, Entity player)
    {
        TurnOn("/ai goal 알아서");
        // 문구 고침 검수 S5: the rule areas named as the switches stand (craftscript.off / movescript.off: those goals go to the decision model)
        string rules = "채집 스크립트" + (AITestSwitches.CraftScript ? "·제작 규칙" : "") + (AITestSwitches.MoveScript ? "·이동 규칙" : "");
        AIPlayerSpikeMod.Reply($"AI 알아서 모드: {AIAgent.Cur.Name}(구독 CLI)가 다음 목표를 정하고, 행동을 고르는 것은 {rules}, 규칙이 맡지 않는 목표(따라가기·농사·정비 등)는 판단 모델({AIBrain.Settings().model}). /ai stop 으로 끔.");
        Report(server, player, "auto_on");   // also under a goal now: the upper LLM looks at it (합의 2·3)
    }

    private static void TurnOn(string why)
    {
        Auto = true; _rejected = null; _events.Clear(); S._down = null; S._downTold = false; _retryAt = -1f;
        S.PlanDrop.Clear();   // 실행층 정비 ① 검수 반영 12: a plan's dropped steps from before the stop are not said again
        AIPlayerSpikeMod.Log($"PLANNER: auto on ({why})");
    }

    // The host spoke to this member in chat (a line with its @mention or @모두; AIPlayerSpikeMod.TryHandleMention, which
    // put the line into Chat). Reported now whatever the mode (auto stays as it is); a goal the answer sets keeps the
    // upper LLM watching while it runs.
    public static void OnHostSaid(World server, Entity player, string text, int lineSeq = 0, bool direct = true)
    {
        float now = Time.realtimeSinceStartup;
        // TEST ONLY /ai upper off (검수 반영 5): the host's words of the off time are thrown away — no instruction is
        // kept, the line is not new for a later report, and the host is told (there is no other answer in the chat)
        if (AITestControl.UpperOff)
        {
            S._chatSeen = Chat.LastSeq;
            AIPlayerSpikeMod.Log($"TEST-ONLY upper off: host words dropped (no instruction kept, no upper-model call): '{Trim(text, 160)}'");
            AIPlayerSpikeMod.Reply($"[시험용] {AIAgent.Cur.Name}: 위쪽 LLM이 꺼져 있어 이 말은 전하지 않고 버림(다시 켜도 전해지지 않음). 켜기: /ai upper on");
            return;
        }
        AIVitals.GraveHelpHeard(text, direct);   // 무덤 도움 요청 ((라) 2026-11-16): the host's line naming this member (not only @모두) is the reply to its open help requests
        S.HostOrderSeq++; S._hostAskedAgain = false; S._hostTries = 0;
        // a new instruction does not overwrite an earlier open one (재검수 R3); the same words again replace it (실기 D13)
        S.Orders.Add(HostTileNow(server, player, new HostOrder { Id = S.HostOrderSeq, Text = text, At = now, State = "받음", Line = lineSeq > 0 ? "chat#" + lineSeq : "" }), OnOrderChanged, OnOrderReplaced);   // 검수 2 N1: the host's chat line (its Chat seq), the same for every member it went to
        AIPlayerSpikeMod.Log($"PLANNER: host said '{Trim(text, 160)}' (instruction #{S.HostOrderSeq}, open {S.Orders.OpenAll().Count}){(_req != null ? $" (report #{_reqReport} on the way; this one waits)" : "")}");
        // the upper LLM cannot answer for now: the host hears it (검수 F7); the words wait for the retry time
        if (S._down != null && now < _retryAt)
            AIPlayerSpikeMod.Reply($"[{AIAgent.Cur.Name}] 지금 위쪽 LLM을 쓸 수 없음({Trim(S._down, 80)}). 약 {math.max(1f, math.ceil((_retryAt - now) / 60f)):F0}분 뒤 이 말에 답합니다.", ChatKind.Error);
        Report(server, player, "host_said");
    }

    // 기지범위LLM S4 C6 (설계 9.2 · 9.3): the mod's own words in a member's name (the base area's questions, 'answer received', the
    // place told again when the upper LLM cannot) — the same as that member's say (the shared talk and the chat line, whole)
    public static void SayFor(AIAgent a, string text)
    {
        if (a == null || string.IsNullOrEmpty(text)) return;
        using (AIAgent.Enter(a)) Say(text);
    }
    // 기지범위LLM S4 C6 (설계 9.3 N2): whether this member's upper LLM can take a host line now — not off (TEST ONLY /ai upper off),
    // not down before its retry time (the two cases OnHostSaid tells the host the line is dropped / answered later)
    public static bool UpperUsable() => !AITestControl.UpperOff && !(S._down != null && Time.realtimeSinceStartup < _retryAt);

    // A member's say goes into the shared talk (and the chat window). 채팅-글자수 (2026-11-23, user: "대화는 그냥 다 잘리지
    // 않게"): the whole say everywhere — the chat window wraps a long line, and the shared talk the others read is not cut
    // (it was cut at 80 + "…" before)
    private static void Say(string say)
    {
        Chat.Add(Time.realtimeSinceStartup, AIAgent.Cur.Id, AIAgent.Cur.Name, null, false, say, AIExperience.ChatExtra(say, AIExperience.TileNow()));   // M2 L9: the world chat file keeps the whole say
        AIPlayerSpikeMod.Reply($"[{AIAgent.Cur.Name}] {say}", ChatKind.Say);
        AIExperience.ChatSaid(say, _reqTrigger, S._ansAbout);   // kept in this character's memory (호스트-기억), the whole say
    }

    // /ai stop, /ai goal 없음 (재검수 R1): nothing is watched after it, the owed plan call goes, and the open host
    // instructions close as 멈춤 with an event, so the next mention's answer does not set the stopped work again.
    public static void Disable(string why, World server = null, Entity player = default)
    {
        S._down = null; S._downTold = false;
        _pendingTrigger = null;   // a waiting report (a mention with auto off too) goes as well
        S.JoinStart.Clear();      // a start on its own still owed from the join goes too
        var st = S;
        SalvageCut($"호스트가 멈춤({why})", false);   // 실행층 정비 ① P3 (검수 1): the stop's event stays; no report of its own
        S.Idle.Stop("호스트가 멈춤");   // 실행층 정비 ① 커밋 6: no idle work after /ai stop
        TidyWaitClose("/ai stop"); HostHeldRelease("stop");   // 안 쓰는 물건 정리 X2 (재검수 R4-3): the 정리 전용 대기 does not walk again when the stop is lifted
        string ev = AIPlanStop.Apply(st.Plan, st.Orders, why, OnOrderChanged, ref st._owedPlanTrigger, ref st._planEndedSource, ref st._planNext, ref st.HeldWatch);
        if (ev != null) { AddEvent(ev, true); AIPlayerSpikeMod.Log($"PLANNER: {AIAgent.Cur.Name} stopped by the host ({why}): {ev}"); }
        if (server != null) K3GoneNow(server, player, Time.realtimeSinceStartup);   // K3 실기 결함 4: the K3 gather that went with the plan is noted now (also under the test hold)
        if (!Auto && _req == null) return;
        Auto = false;
        if (_req != null) { try { _req.Abort(); _req.Dispose(); } catch { } _req = null; Dropped++; AIPlayerSpikeMod.Log($"PLANNER: request dropped ({why})"); AlertsSettled(false); BagTidyAnswerEnd(_reqReport, false); }   // 안 쓰는 물건 정리 고침 1 (하-1): BagTidyAnswerEnd
        _pendingTrigger = null;
        AIPlayerSpikeMod.Log($"PLANNER: auto off ({why})");
    }

    // A host /ai goal (AIGoals.SetGoal source "host"): it is the host's instruction now; with the upper LLM on it is
    // reported (host_goal) so the LLM answers and keeps looking at it (it may put it off, 합의 2).
    public static void OnHostGoal(World server, Entity player, string text)
    {
        if (_hostGoOn) { AIPlayerSpikeMod.Log($"PLANNER: host store goes on to its next share ('{text}') — the same host order, no host_goal report"); return; }   // 상자분류정리 K5 재검수 B'5
        if (_req != null) AIPlayerSpikeMod.Log($"PLANNER: host set a goal ('{text}') while report #{_reqReport} is in flight; its answer will be stale");
        S.HostOrderSeq++; S._hostAskedAgain = false; S._hostTries = 0; S.HeldWatch = false;
        HostHeldRelease("host_goal");   // 안 쓰는 물건 정리 X2 (design 2-9)
        SalvageCut("호스트가 /ai goal로 목표를 걸어 건네지 않음", false);   // 실행층 정비 ① P3 (검수 1): the stop rides on the host_goal report below (반영 확인 2: not queued again as plan_step_failed)
        // the instructions the plan put down was following are put off (still open in the report); the host goal is the
        // latest now
        if (S.Plan.Active) S.Orders.PutOff(S.Plan.Source, null, "호스트가 /ai goal로 다른 목표를 걸어 미뤄짐", "host /ai goal", OnOrderChanged);
        foreach (var o in S.Orders.Carried("host")) SetOrder(o, "멈춤", "호스트가 새 /ai goal로 바꿈", "host /ai goal");   // the host goal it replaces
        S.Orders.Add(HostTileNow(server, player, new HostOrder { Id = S.HostOrderSeq, Text = "/ai goal " + text, At = Time.realtimeSinceStartup, State = "따름", Note = "호스트가 직접 목표로 걸었음", Source = "host", Line = "cmd#" + AIPlayerSpikeMod.HostCommandSeq }), OnOrderChanged, OnOrderReplaced);   // 검수 2 N1: one /ai command, every member it named
        if (S.Plan.Active) { S.Plan.Stop("호스트가 /ai goal로 목표를 걸었음"); S._planNext = false; }
        K3GoneNow(server, player, Time.realtimeSinceStartup);   // K3 실기 결함 4: noted at the stop
        AddEvent($"호스트가 목표를 줌({text})");
        Report(server, player, "host_goal");   // a goal is running now: watched whatever the mode
    }

    public static void OnGoalEnded(World server, Entity player, string trigger, string goalText, string why, string source)
    {
        if (HostStoreGoOn(server, player, trigger, goalText, source)) return;   // 상자분류정리 K5 4-3-3 (재검수 B'5): a host store done with a share left → the next share (off: nothing)
        bool done = AIPlanRules.StepDone(trigger);
        // a plan (합의 3e): a step that ended well starts the next one on the next tick without a call
        if (S.Plan.Owns(source))
        {
            AIShare.OwedStoreEnded(S.Plan.Current, done);   // K5b N3: a store of another's share set into a base chest that ended not done rests 10 min (else nothing)
            // 실행층 정비 ① P3: a give run first while the plan stops ended — the next one goes; a failed one does not
            // give first again, and the stop's own report waits for the last one (SalvageFinish)
            // 검수 1 작은 것 8: given only when the give was confirmed (a step.stop ends it "done" without a receipt)
            if (S.Plan.Salvaging) { bool given = done && AIInventory.Delivered(S._salvGoal); SalvageGoalEnded(server, player, given ? SalvageOutcome.Given : SalvageOutcome.Kept, given ? "" : Trim($"{trigger}: {why}", 80)); return; }
            // 제작 K3 (AIPlanner.CraftK3.cs): the gather step put in while blocked ended — noted; not done: passed over, the blocked step again
            if (K3StepEnded(server, player, done, trigger, goalText, why)) return;
            if (done) K1TakeDone(Time.realtimeSinceStartup);   // K1 실기 결함 8: the take ended well — its open wait ends '가공 끝'
            if (done) OverlapPutDone(source, goalText);   // 제련 겹침 G2: a put step of this plan that ended done (what it put, for an overlap answer)
            // 공용생활 큐 (G1 · T1, AIPlanner.Share.cs): the owed deposit right after a step that ended well, the tidy at the plan's end
            // (the 공용 side's lists; a last step followed by one of them has a next step now — N7, T1 and plan_done in this order)
            if (done && S.Plan.IsFirst(S.Plan.Current)) S.Plan.FirstDone();   // 제작 Celeris K1 검수 R1: a step done first that ended well is done now (never put back)
            if (done) ShareAfterDone(server, player, goalText, source);
            if (done) RouteDone(server, player, S.Plan.Current);   // 상자분류정리 K5 4-3-2 4: an original's last route step — the rest once more (B'4), its line (C6)
            if (done && S.Plan.HasNext)
            {
                // 재실기 N7 (user decision 가): the step took results into the bag that no later step uses — the plan waits and
                // the upper LLM is asked once whether to keep, store or give them (keep: the next step starts as it was)
                string unused = AISmelt.UnusedAfterStep(source, goalText);
                if (S._deferEnd != null) unused = null;   // 제련 겹침 안전망 A (4-3 동작 3): a deferred take took nothing to count — no N7 pause
                float nowP = Time.realtimeSinceStartup;
                if (AIPlanRules.PauseAfterStep(unused, S.Plan.HasNext, UpperAskable(nowP)))
                {
                    var rest = S.Plan.Rest().ConvertAll(x => x.Text);
                    S.Plan.Pause(AISmeltRules.PauseNote(unused, rest)); S._pausedAt = nowP; S._pauseReport = 0;
                    AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{S.Plan.Current?.Text}' ended ({trigger}) and took {unused} that no later step uses; next '{rest[0]}' waits for the upper LLM ({AIPlanRules.PauseTrigger})");
                    AddEvent($"계획 {S.Plan.Index + 1}/{S.Plan.Count}단계 끝: {goalText}. 완료 근거 {why}", true);
                    _lastGoalText = goalText; _lastWhy = why; _lastSource = source; S._lastGoalAt = Time.realtimeSinceStartup;
                    Report(server, player, AIPlanRules.PauseTrigger);
                    return;
                }
                AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{S.Plan.Current?.Text}' ended ({trigger}); next '{S.Plan.Rest()[0].Text}' without a call");
                AddEvent($"계획 {S.Plan.Index + 1}/{S.Plan.Count}단계 끝: {goalText}. 완료 근거 {why}", true);
                S._planNext = true;
                return;
            }
            if (done)
            {
                if (S.Plan.Count > 1) trigger = "plan_done";
                // a report sent while this plan ran is on the way (실게임3 M1): its answer is not stale for this end, and the
                // plan_done / goal_done call is owed instead of sent — the answer decides (AIPlanRules.OwedCallGoes)
                if (_req != null && S._reqPlanSource != null && S._reqPlanSource == S.Plan.Source) { S._planEndedSource = S.Plan.Source; S._owedPlanTrigger = trigger; }
                AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: plan of {S.Plan.Count} steps done{(S._owedPlanTrigger != null ? $" (report #{_reqReport} about it on the way: {trigger} owed, not sent)" : "")}");
                if (S.Plan.Count > 1) AddEvent($"계획 {S.Plan.Count}단계를 모두 끝냄(마지막: {goalText}). 완료 근거 {why}", true);
                else if (S._owedPlanTrigger != null) AddEvent($"목표 끝: {goalText}. 완료 근거 {why}", true);
                BagTidyPlanDone(S.Plan.Source);   // 안 쓰는 물건 정리 X2: the end report's tidy_ask mark (가), the plan's stash names end
                S.Plan.Clear();
            }
            else
            {
                // 제작 Celeris K1 (3-5): a step done first while the smelting runs that ended not done goes back to its place and the
                // take is the step again — no give-first, no stop, no report (it runs again in its own turn; blocked then, as before)
                if (S.Plan.IsFirst(S.Plan.Current) && K1PutBack(server, player, Time.realtimeSinceStartup, "blocked", $"{trigger}: {why}")) return;
                if (RouteBlocked(server, player, trigger, why)) return;   // 상자분류정리 K5 재검수 B'1: a route step blocked → the rest expanded again (twice per original; off: nothing)
                // 공용생활 큐 (R1): a deposit / tidy step code put in that ended not done is passed over — never the give-first, the plan goes on
                string kind = S.Plan.KindOf(S.Plan.Current);
                if (AIPlanShare.Soft(kind)) { SoftSkip(server, player, S.Plan.Current, kind, $"{trigger}: {why}"); return; }
                // 제작 K3 손 규칙 (AIPlanner.CraftK3.cs): a craft step blocked for want of materials — mine the raw material while the answer is
                // awaited (a gather step in front of it, the report as it would go), or wait for the way read; no: the stop below as before
                if (K3Blocked(server, player, trigger, goalText, why, source)) return;
                AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{S.Plan.Current?.Text}' ended {trigger}; the rest stops ({S.Plan.Rest().Count} steps)");
                string ev = $"계획 {S.Plan.Index + 1}/{S.Plan.Count}단계에서 멈춤: {goalText}";
                // 실행층 정비 ① P3: the gives first; the instruction note, last goal and report wait for them
                if (TrySalvage(server, player, $"{goalText}: {why}", trigger, ev, Trim($"{goalText}: {why}", 120), goalText, why, out string kept)) return;
                AddEvent(WithKept(ev, kept), true);
                S.Plan.Stop($"{goalText}: {why}");
                IdleStart(server, player, $"{goalText}: {why}");   // 실행층 정비 ① 커밋 6
            }
        }
        // the host's instruction carried by this goal (a host /ai goal, or the LLM goal or plan that follows it)
        S.Orders.GoalEnded(source, done, Trim($"{goalText}: {why}", 120), OnOrderChanged);
        // 사용자 플레이 3 A2: a plan / goal ended well with auto off — the idle work starts, so the periodic look keeps asking (the report below is its first call)
        if (AITestSwitches.CraftScript && AIIdleWork.StartAfterDone(Auto, done, S.Plan.Active, AIBrain.Goal.IsReal, S.Idle.Active, source)) IdleStart(server, player, $"{goalText}: 끝남", true);
        _lastGoalText = goalText; _lastWhy = why; _lastSource = source; S._lastGoalAt = Time.realtimeSinceStartup;
        if (!Auto && string.IsNullOrEmpty(source)) return;   // a real goal ended (the goal is already cleared here): reported
        if (S._owedPlanTrigger != null && trigger == S._owedPlanTrigger && _req != null) return;   // owed (M1): the answer on the way decides
        Report(server, player, trigger);
    }

    // The upper LLM can be asked now: not down (limit, login, bridge) before its retry time, not the test hold, not
    // switched off for a test (/ai upper off).
    private static bool UpperAskable(float now) => !AITestControl.Held && !AITestControl.UpperOff && !(S._down != null && now < _retryAt);

    // 재실기 N7: the plan waiting after a step (Plan.Paused) goes on to its next step when the report sent for it was
    // answered without replacing the plan (keep, ask, a refusing hold, a set none of whose steps could be taken), when
    // that report failed or its answer was dropped, or when no answer came in time (AIPlanRules.PauseEnds). A set or a
    // stopping hold already replaced or stopped the plan (Paused is gone with it). answered: the report whose answer or
    // failure was just handled, or -1 (the per-tick time check).
    internal static void PauseSettle(int answered, float now)
    {
        if (S.Plan.Paused == null) { S._pauseReport = 0; return; }
        if (!AIPlanRules.PauseEnds(true, S._pauseReport, answered, now - S._pausedAt)) return;
        bool late = answered != S._pauseReport || S._pauseReport == 0;
        S.Plan.Resume(); S._pauseReport = 0;
        if (AIGoals.Goal.IsReal) { AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: the wait after step {S.Plan.Index + 1} ends; another goal runs, the plan stays"); return; }
        S._planNext = true;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: {(late ? $"no answer in {AIPlanRules.PauseMaxSeconds:F0}s" : $"report #{answered} settled without a new plan")}; next '{S.Plan.Rest()[0].Text}' starts");
        AddEvent($"계획 {S.Plan.Index + 1}/{S.Plan.Count}단계 뒤 기다림 끝: 다음 단계 '{S.Plan.Rest()[0].Text}' 시작{(late ? "(답이 오지 않음)" : "")}", true);
    }

    // K3, K5 and K5b N3 route the received first step on the next tick. An existing goal ends in ReceiveFailed's order.
    private static bool DeferReceivedFirstStep(World server, Entity player, float now, string endReason, string cancelReason, string stopReason)
    {
        bool ran = AIBrain.Goal.IsReal;
        foreach (var action in AIPlanReceive.FailSteps(ran))
            switch (action)
            {
                case AIPlanReceive.FailStep.EndGoal: AIGoals.ClearGoal(new GoalEnd(endReason, "cancelled")); break;
                case AIPlanReceive.FailStep.CancelChoices: AIBrain.CancelPendingChoices(cancelReason); break;
                case AIPlanReceive.FailStep.StopBody: AIBody.Stop(server, player, now, stopReason, true); break;
            }
        S._startCurrent = true;
        return ran;
    }

    // Initial preparation for a newly advanced, moved or already selected step.
    private enum StepStart { Handled, Rejected, Ready }
    private static (StepStart outcome, string reason) PreparePlannedStep(World server, Entity player, float now, ref PlanStep st, bool restartCurrent = false)
    {
        if (!restartCurrent)
        {
            // G5 / R3: settle a departure's deposits and tidy steps. D-S1 rule 6: return with a full bag.
            st = ShareBeforeStep(server, player, st, S.Plan.IsFirst(st));
            st = DeferReturnBefore(server, player, st);
        }
        // K3 skips redundant chest craft/place. K5 may replace st with a role chest route.
        // K5b N3 checks the resulting store for another member's share.
        if (ChestStepGate(server, player, st) || StoreRouteGate(server, player, ref st, now) || OwedStoreGate(server, player, st))
            return (StepStart.Handled, null);

        // A step put in by code keeps the old walk through its goal check.
        if (!restartCurrent) S._shareWalkDirty = true;
        AIStepShort.Clear();
        string bad = CheckGoal(server, player, st.Do, st.Item, st.Count, st.Where, st.Keep, st.Slot, st.Mode, st.Second, st.MaxCount, st.MaxOrder);
        if (restartCurrent) S._shareWalkDirty = true;
        string kind = S.Plan.KindOf(st);
        // R1: a soft deposit/tidy rejection skips the step before the caller tries replenishment or salvage.
        if (bad != null && AIPlanShare.Soft(kind))
        {
            SoftSkip(server, player, st, kind, "시작할 수 없음 — " + bad);
            return (StepStart.Handled, null);
        }
        return bad == null ? (StepStart.Ready, null) : (StepStart.Rejected, bad);
    }

    // The next step of the plan (from Tick, the frame after the step before ended). It is checked like a goal of an
    // answer now; one that cannot start stops the plan and asks at once (plan_step_failed). The host instructions the plan
    // carried are stuck (막힘, still open: 실게임4 K2), not left followed by a plan that is gone.
    private static void StartNextStep(World server, Entity player, float now)
    {
        if (!S.Plan.Active || AIBrain.Goal.IsReal) return;   // stopped meanwhile, or another goal came
        if (AIDetonate.LockedFor(AIAgent.Cur)) { S._planNext = true; return; }   // 시한 잠금: the step waits (AIPlanLockGate.Tick → Wait), it starts on a tick after the lock
        var st = S.Plan.Advance();
        if (st == null) return;
        var (outcome, bad) = PreparePlannedStep(server, player, now, ref st);
        if (outcome == StepStart.Handled) return;
        if (outcome == StepStart.Rejected)
        {
            // 실행층 정비 ① 커밋 5 (5-3 자리 2): a short step gets one more P1 · P2 first (C5, once); a give is short only with its recipient in view
            if (AITestSwitches.CraftScript && AIStepShort.Marked && C5Fill(server, player, st, bad)) { StartCurrentStep(server, player, now); return; }
            StepCannotStart(server, player, now, st, bad, false);
            return;
        }
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{st.Text}' starts");
        SetGoalFrom(server, player, st.Do, st.Item, st.Count, S.Plan.Source, st.Where, st.Keep, st.Slot, st.Mode, st.Second, st.MaxCount, st.MaxOrder, st.CountIs);
        ApplyStepExtras(st);   // 채집 손 규칙 K1
    }

    // The 'cannot start' branch of a plan step (StartNextStep after Advance; 커밋 5: a received plan's first step and a step put
    // in front by code, without Advance): the gives first, then the stop and its report — queued when inside Apply (지킬 것 6)
    private static void StepCannotStart(World server, Entity player, float now, PlanStep st, string bad, bool queue)
    {
        BagTidyMissing(st, bad);   // 안 쓰는 물건 정리 X2b (M5): BAGTIDY-MISSING when a tidy put the item in within the hour
        {
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{st.Text}' cannot start: {bad}");
            string ev = $"계획 {S.Plan.Index + 1}단계를 시작할 수 없어 멈춤: {st.Text}";
            // 실행층 정비 ① P3: the gives first; the instruction note and the report wait for them
            if (TrySalvage(server, player, $"{st.Text}: 시작할 수 없음 — {bad}", "plan_step_failed", ev, Trim($"{st.Text}: 시작할 수 없음 — {bad}", 120), null, null, out string kept)) return;
            S.Orders.GoalEnded(S.Plan.Source, false, Trim($"{st.Text}: 시작할 수 없음 — {bad}", 120), OnOrderChanged);
            S.Plan.Stop($"{st.Text}: 시작할 수 없음 — {bad}");
            IdleStart(server, player, $"{st.Text}: 시작할 수 없음");   // 실행층 정비 ① 커밋 6
            AddEvent(WithKept(ev, kept), true);
            if (queue) { if (_pendingTrigger == null || PlanInbox.Priority("plan_step_failed") > PlanInbox.Priority(_pendingTrigger)) _pendingTrigger = "plan_step_failed"; _retryAt = now; }
            else Report(server, player, "plan_step_failed");
        }
    }

    // The answer's "step" with keep / ask (2026-11-08 목표계층): count changes the current gather/craft step's quantity
    // (more farming, or a lower count down to what is already acquired: the program completes the step then); stop ends
    // the current step now through the same path as a completed step (the plan goes on, the last step reports). A step the
    // game cannot take goes in the next report's last_answer_rejected. Returns what was done (for tests and the log).
    // review 막음-1 (2026-11-08): bound = the answer comes for a report (reported = the step that report showed). When the
    // plan moved on while the answer was in flight (the step completed, another step or goal started), the step answer
    // is not applied to the new step: it is named in the next report's last_answer_rejected. Direct calls (tests, no
    // report) pass bound = false.
    internal static string ApplyStep(World server, Entity player, float now, int count, bool stop, AIGoal reported = null, bool bound = false)
    {
        var g = AIGoals.Goal;
        if (bound && !ReferenceEquals(g, reported))
        {
            string then = reported != null && reported.IsReal ? $"'{reported.Text}'" : "단계 없음";
            NoteRejected($"step{(stop ? ".stop" : $".count {count}")}: 보고 뒤 단계가 바뀌어 적용하지 않음(보고 때 {then}, 지금 {(g.IsReal ? $"'{g.Text}'" : "단계 없음")})");
            return "refused: step changed";
        }
        if (stop)
        {
            if (!g.IsReal) { NoteRejected("step.stop: 지금 단계가 없음"); return "stop refused: no step"; }
            // review 고칠 것-4: like the program's completion, a stop waits through a close fight (the swing or retreat is
            // not cut); it is applied when the fight ends, and dropped if the step changes meanwhile (TickPendingStop)
            if (AIBrain.InCombatNow)
            {
                S._pendingStop = g; S._pendingStopReport = _reqReport;
                AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} step.stop for '{g.Text}' held until the close fight ends");
                AddEvent($"위쪽 LLM의 단계 끝냄은 근접전이 끝나면 적용: {g.Text}", true);
                return "stop pending: fight";
            }
            EndByStop(server, player, now, g, _reqReport);
            return "stopped";
        }
        if (count == -1) return "nothing";
        bool countable = AIGoals.StepAcquired(server, player, out long acquired, out _);
        string why = AIStepRules.CountCheck(g.IsReal, countable, acquired, count, g.maxCount);
        if (why != null) { NoteRejected($"step.count {count}: {why}"); return "count refused: " + why; }
        int was = g.count;
        if (was == count) return "count unchanged";
        g.count = count;
        AIBrain.GatherMoreCount(server, player, count);   // gathermore: at or under the progress the step ends at the next check, over it the keep-going waits for the new count
        if (S.Plan.Owns(g.source) && S.Plan.Current != null) S.Plan.Current.Count = count;
        AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} step.count {was} -> {count} for '{g.Text}' (acquired {acquired})");
        AddEvent($"위쪽 LLM이 단계 수량을 바꿈: {was} → {count} ({g.Text}, 확보 {acquired})", true);
        return $"count {was}->{count}";
    }

    private static void EndByStop(World server, Entity player, float now, AIGoal g, int report)
    {
        string text = g.Text, source = g.source;
        S._pendingStop = null;
        AIPlayerSpikeMod.Log($"PLANNER: report #{report} step.stop: '{text}' ended by the upper LLM");
        AddEvent($"위쪽 LLM이 단계를 끝냄: {text}", true);
        AIGoals.EndGoal(server, player, now, new GoalEnd(ExpRun.UpperStopWhy, "completed"), EndOrder.ClearStopReport,
            "위쪽 LLM이 단계를 끝냄", "goal_done", text, "위쪽 LLM이 이 단계를 끝냄(step.stop)", source);
    }

    // What a hold answer means (AIPlanRules.Hold, 재실기 N6), read before the answer's order changes the latest
    // instruction (Apply): was that instruction still new, and does a goal or plan run?
    private static HoldMeaning HoldMeaningNow(string order)
    {
        var lo = S.Orders.Latest;
        // 검수 G3: the ① idle work is work running too — a hold declining the host's new request leaves it going (as keep)
        return AIPlanRules.Hold(order, lo != null && AIPlanRules.OrderApplies(S._reqOrderSeq, lo.Id), lo?.State, AIGoals.Goal.IsReal || S.Plan.Active || S._planNext || S.Idle.Active);
    }

    // A hold answer. Refuse: the host's new request is declined (the answer's order field already made it 미룸 / 포기);
    // the goal / plan that was running before it goes on, untouched. Stop (검수 B1): the current goal / plan is put down
    // and the member stands; the host's instruction is not wiped, it stays put off (미룸). Either way the member stays
    // watched (2-minute look and triggers) so it can come back to the put-off request (every hold, on purpose: 재검수 R4,
    // user decision 3d).
    private static void ApplyHold(World server, Entity player, float now, PlanAnswerJ a, HoldMeaning meaning, HostOrder lo, float secs, string recall)
    {
        if (meaning == HoldMeaning.Refuse)
        {
            OwedSettle("keep", false, now);   // the goal / plan goes on, as with keep
            Applied++;
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, "hold-refuse", "", a.why, a.say, "", secs, recall, S._ansAbout);
            string running = AIGoals.Goal.IsReal ? $"'{AIGoals.Goal.Text}'" : S.Plan.Active ? $"계획 {S.Plan.Index + 1}/{S.Plan.Count}단계" : "하던 일";
            AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} hold declines host instruction #{lo?.Id} (now {lo?.State}); {running} goes on");
            AddEvent(Trim($"호스트 부탁 #{lo?.Id}을(를) 지금 하지 않음({lo?.State}, hold): {(string.IsNullOrEmpty(a.say) ? a.why : a.say)}. 하던 {running}은(는) 그대로 계속함", 240), true);
            S.HeldWatch = true;
            return;
        }
        OwedSettle(a.decision, false, now);
        Applied++;
        AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, a.decision, "", a.why, a.say, "", secs, recall, S._ansAbout);
        string planSrc = S.Plan.Active ? S.Plan.Source : null, goalSrc = AIGoals.Goal.IsReal ? AIGoals.Goal.source : null;
        if (S.Plan.Active) S.Plan.Stop($"hold: {Trim(a.why, 80)}");
        K3GoneNow(server, player, now);   // K3 실기 결함 4: noted at the stop
        if (AIGoals.Goal.kind != GoalKind.None)
        {
            AIGoals.ClearGoal(new GoalEnd(ExpRun.UpperHoldWhy + Trim(a.why, 80), "cancelled"));
        }
        AIBrain.CancelPendingChoices("upper LLM hold");
        AIBody.Stop(server, player, now, "위쪽 LLM이 멈춤", true);
        if (AIBrain._sd) { AIBrain._sd = false; AIBrain.Revision++; AIBrain.AbortRequest("AI stopped self-defence"); }
        bool loFollows = lo != null && AIPlanRules.OrderApplies(S._reqOrderSeq, lo.Id) && !AIPlanRules.HoldPutsOff(a.order);
        S._orderAbout = S._ansAbout;   // the hold's own instruction changes (the goal end above carried none)
        try
        {
            if (lo != null && AIPlanRules.OrderApplies(S._reqOrderSeq, lo.Id) && AIPlanRules.HoldPutsOff(a.order) && (lo.State == "받음" || lo.State == "따름"))
                SetOrder(lo, "미룸", string.IsNullOrEmpty(a.say) ? a.why : a.say, "hold: " + a.why);
            // the other followed instructions the goal / plan put down carried are put off too (they stay open to come back to)
            string pnote = Trim("hold로 내려놓음: " + (string.IsNullOrEmpty(a.say) ? a.why : a.say), 120);
            S.Orders.PutOff(planSrc, loFollows ? lo : null, pnote, "hold", OnOrderChanged);
            S.Orders.PutOff(goalSrc, loFollows ? lo : null, pnote, "hold", OnOrderChanged);
        }
        finally { S._orderAbout = null; }
        S.HeldWatch = true;   // every hold, on purpose (재검수 R4, user decision 3d): asked again every 2 minutes until a set or /ai stop
    }

    // review 고칠 것-4: the held step.stop — applied once the close fight is over; dropped when the step changed meanwhile.
    // Called every brain tick next to AIGoals.CheckDone. True when it ended the step.
    public static bool TickPendingStop(World server, Entity player, float now)
    {
        var p = S._pendingStop;
        if (p == null) return false;
        if (!ReferenceEquals(AIGoals.Goal, p) || !p.IsReal)
        {
            S._pendingStop = null;
            AIPlayerSpikeMod.Log($"PLANNER: held step.stop of report #{S._pendingStopReport} dropped: the step changed");
            return false;
        }
        if (AIBrain.InCombatNow) return false;
        EndByStop(server, player, now, p, S._pendingStopReport);
        return true;
    }

    // review 작은 것 2: rejection notes of one answer are joined, never overwritten
    internal static string AppendRejected(string was, string why) => string.IsNullOrEmpty(why) ? was : string.IsNullOrEmpty(was) ? why : was + " / " + why;

    // A part of a taken answer the game did not apply: added to the next report's last_answer_rejected.
    private static void NoteRejected(string why)
    {
        _rejected = AppendRejected(_rejected, why);
        AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} not applied: {why}");
    }

    // Back up after a down: report (the goal keeps running meanwhile). A host goal is questioned too now: the upper LLM
    // may put the host's instruction off after dying on it (합의 2). One down is told once (검수 F4): not again when its
    // fight already called (fight_end).
    public static void OnBackUp(World server, Entity player)
    {
        if (!Watching) return;
        if (AIPlanRules.DownTold(AIVitals.Downs, S._downsTold)) { AIPlayerSpikeMod.Log($"PLANNER: back_up not reported (down #{AIVitals.Downs} already told by fight_end)"); return; }
        S._downsTold = AIVitals.Downs;
        var g = AIBrain.Goal;
        _lastGoalText = !g.IsReal ? _lastGoalText : g.Text;
        _lastWhy = !g.IsReal ? _lastWhy : "이 목표를 하다가 쓰러져 코어에서 다시 일어남(목표는 아직 진행 중)";
        _lastSource = !g.IsReal ? _lastSource : g.source;
        if (g.IsReal) S._lastGoalAt = Time.realtimeSinceStartup;
        Report(server, player, "back_up");
    }

    // A fight AIExperience recorded ended (no enemy within 7 tiles on screen for 5 s). It is reported once when it ended
    // below half health or with a down in it (AIFightLog.ShouldReport); other fights are not (they reach the next
    // report as recent_fights). The fight itself is the action model's; the upper LLM decides what to do after it.
    public static void OnFightEnded(World server, Entity player, FightRecord f)
    {
        AIBrain.GatherMoreFight(f);   // gathermore: a fight of fight_end's kind stops a step going on past its count (watched or not)
        bool downTold = f.Downs > 0 && AIPlanRules.DownTold(AIVitals.Downs, S._downsTold);
        if (!Watching || !AIFightLog.ShouldReport(f, downTold)) { if (Watching && downTold) AIPlayerSpikeMod.Log("PLANNER: fight_end not reported (its down was told by back_up)"); return; }
        if (f.Downs > 0) S._downsTold = AIVitals.Downs;
        S.FightCalls++;
        AIPlayerSpikeMod.Log($"PLANNER: fight_end trigger #{S.FightCalls} (downs {f.Downs}, health {f.EndHp}/{f.MaxHp}, damage {f.Damage}){(_req != null ? $" (report #{_reqReport} on the way; this one waits)" : "")}");
        Report(server, player, "fight_end");
    }

    // 2026-11-08 장비 상태 (user: "내구도 30퍼센트 정도에서 하고 부서졌을때도 하고"): a mining tool or melee weapon going under 30%
    // durability calls the upper LLM once (gear_worn), reaching 0 once (gear_broken); repaired back to 30% re-arms it
    // (Core/AIGearWear GearWatch). In a fight the call waits for the fight's end. Not watched: nobody to ask, dropped.
    private static void TickGear(World server, Entity player, float now)
    {
        if (now < S._gearNextAt) return;
        S._gearNextAt = now + 1f;
        List<GearItem> items;
        try { items = AIGearState.Read(server, player); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: gear read failed", e); return; }
        S.Gear.Observe(items);
        if (S.Gear.PendingCount == 0) return;
        if (!Watching) { AIPlayerSpikeMod.Log($"PLANNER: gear call not sent (not watching): {S.Gear.PendingCount} item(s)"); S.Gear.DropPending(); return; }
        items = AIMaintenance.WithRepair(server, player, items);   // unusedfix-8c (sim-repair V1, code-review-8c 중-3): the gear_broken alert's repair facts, read only for a call
        if (!S.Gear.TryTake(AIBrain.InCombatNow, items, out string trigger, out string text))
        {
            if (S.Gear.Deferred && !S._gearDeferLogged) { S._gearDeferLogged = true; AIPlayerSpikeMod.Log("PLANNER: gear call waits for the fight to end"); }
            return;
        }
        S._gearDeferLogged = false;
        // 검수 작은 것 10: the words go to the report once, in gear_alert (not also to events: the same sentence twice); a
        // second call before the report took the first keeps both
        S.GearAlert.Add(text);
        AIPlayerSpikeMod.Log($"PLANNER: {trigger} trigger: {text}{(_req != null ? $" (report #{_reqReport} on the way; this one waits)" : "")}");
        Report(server, player, trigger);
    }
    internal static string TakeGearAlert() => S.GearAlert.Take();

    // 실기 D8: the report on the way was answered and the answer taken (its alerts are done), or it was lost (dropped
    // answer, failure, a cut request): its alerts go back to the next report.
    private static void AlertsSettled(bool taken)
    {
        if (taken) S.Failures.Answered(); else S.Failures.Lost();
        AIVitals.GraveHelpAnswered(taken);   // 무덤 도움 요청 ((라) review fix): a reply the report carried closes only with a taken answer
        if (S.PlanDrop.Settled(_reqReport, taken)) AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: plan_dropped cleared after report #{_reqReport} (plan ended|stopped)");   // 실행층 정비 ① 커밋 7 (5-6, 지킬 것 12)
        if (taken) FindTold(S._findKeys.Answered());   // 첫채집 검수 중요 3: the finds the taken report carried are told now
        else S._findKeys.Lost();
        if (taken) { S.GearAlert.Answered(); S.SmeltAlert.Answered(); S.FindAlert.Answered(); S.OverlapAlert.Answered(); S._ovKeys.Answered(); return; }   // 제련 겹침: smelt_overlap too (its batch keys with it, 검수 중2)
        bool back = S.GearAlert.InFlight != null || S.SmeltAlert.InFlight != null || S.FindAlert.InFlight != null || S.OverlapAlert.InFlight != null;
        S.GearAlert.Lost(); S.SmeltAlert.Lost(); S.FindAlert.Lost(); S.OverlapAlert.Lost(); S._ovKeys.Lost(UnixNowF);
        if (back) AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} not taken: its gear/smelt/find/overlap alert goes again with the next report");
    }

    // 2026-11-08 자동 가공 (user: "넣어 두고 다른 일을 하다 돌아와 꺼내기"): when a share this character put into a furnace-like
    // station is expected done (AISmeltRules.ReadyNow), the upper LLM is called once (smelt_ready) to decide whether to go
    // back for it now or after the step; the running step is not cut (the call is a report; keep goes on). Not while the
    // station is the running smelt step's own, not in a fight, not when nobody watches (the share stays to call later).
    private static void TickSmelt(World server, Entity player, float now)
    {
        if (now < S._smeltNextAt) return;
        S._smeltNextAt = now + 2f;
        if (!Watching || AIBrain.InCombatNow) return;
        // 검수 고칠 것 2: a smelt take step beside a station that seems stopped (material in, nothing moving) — told once
        string stall = null;
        try { stall = AISmelt.TakeStallReport(); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: smelt stall failed", e); }
        if (!string.IsNullOrEmpty(stall)) RequestReplan(server, player, "자동 가공 꺼내기 정체(기다리기는 진척으로 세지 않음): " + stall);
        string text;
        try { text = SmeltReadyText(server, player); }   // 제련 겹침 4-2: S2 (a deferred batch's time put later) behind smeltdefer.on, else AISmelt.TakeReady() as before
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: smelt ready failed", e); return; }
        if (string.IsNullOrEmpty(text)) return;
        // 검수 작은 것 5 (as gear_alert, 검수 작은 것 10): the words go to the report once, in smelt_alert (not also to events:
        // the same sentence twice); a second call before the report took the first keeps both
        S.SmeltAlert.Add(text);
        AIPlayerSpikeMod.Log($"PLANNER: {AISmeltRules.Trigger} trigger: {text}{(_req != null ? $" (report #{_reqReport} on the way; this one waits)" : "")}");
        Report(server, player, AISmeltRules.Trigger);
    }
    internal static string TakeSmeltAlert() => S.SmeltAlert.Take();

    // ---- 첫채집 3 (user 2026-11-27, work/2026-11/2026-11-27-첫채집-설계.md 3): the host keeps the TellOnly rare finds to break
    // himself; the first sighting in a world is told once (finds-told.json shared by every member), a break on a dug way each time.
    // The words are facts only (user: "말투나 그런거 강제하지 말고"): the upper LLM says them its own way. With the upper LLM off
    // (TEST ONLY /ai upper off) a plain fixed line is said in the member's name instead (HEAD Q2).
    private static readonly Dictionary<string, AIFindTold> _findTold = new Dictionary<string, AIFindTold>();
    private static string FindToldPath(string w) => System.IO.Path.Combine(Application.persistentDataPath, "AIPlayers", w ?? "", AIFindTold.FileName);
    private static AIFindTold FindToldOf(string w)
    {
        w = w ?? "";
        if (_findTold.TryGetValue(w, out var t)) return t;
        string json = null;
        try { string p = FindToldPath(w); if (System.IO.File.Exists(p)) json = System.IO.File.ReadAllText(p); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: finds-told read failed", e); }
        t = AIFindTold.Parse(json); _findTold[w] = t;
        return t;
    }
    // 검수 사소 2: written whole through a temp file and a replace (as AIPlanner.Unused): a cut write leaves the last good file
    private static void FindToldSave(string w, AIFindTold t)
    {
        try
        {
            string p = FindToldPath(w), tmp = p + ".tmp";
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
            System.IO.File.WriteAllText(tmp, t.ToJson());
            if (System.IO.File.Exists(p)) System.IO.File.Replace(tmp, p, null); else System.IO.File.Move(tmp, p);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: finds-told write failed", e); }
    }
    // the keys of this member said for sure: told, the file written once
    private static void FindTold(List<(int id, int x, int y)> keys)
    {
        if (keys == null || keys.Count == 0) return;
        string w = S._findKeys.World ?? AIPlayerSpikeMod.WorldId;
        var t = FindToldOf(w);
        if (t.Done(keys, UnixNow)) { FindToldSave(w, t); AIPlayerSpikeMod.Log($"PLANNER: rare_find told: {keys.Count} place(s) written to {AIFindTold.FileName}"); }
    }
    // Reset (the join's end): the words and keys go; the keys not told are owed in their world (told again at the next sighting)
    private static void FindReset()
    {
        var s = S;
        var keys = s._findKeys.ReleaseAll();
        if (keys.Count > 0) { FindToldOf(s._findKeys.World ?? AIPlayerSpikeMod.WorldId).Drop(keys); AIPlayerSpikeMod.Log($"PLANNER: rare_find dropped at the reset, {keys.Count} place(s) owed"); }
        s._findKeys.World = null;
        s.FindAlert.Clear(); s._findQ.Clear(); s._findSayQ.Clear(); s._findFirstAt = -1f; s._findWaitLogged = false; s._findHoldSince = -1f;
    }

    // AIMemory.ScanFinds: a sighting by this member (the member is AIAgent.Cur). A TellOnly find remembered for the first time, or
    // owed (dropped before it was told), is taken to be told unless one of its kind within 10 tiles is told or being told.
    internal static void FindSeen(ObjectID id, int2 tile, int2 size, bool isNew)
    {
        try
        {
            if (!AIRareKinds.TellOnly(id)) return;
            string w = AIPlayerSpikeMod.WorldId;
            var told = FindToldOf(w);
            var s = S;
            // 재검수 N6: words and keys of another world go first (the world's Reset usually did it)
            if (s._findKeys.World != null && s._findKeys.World != (w ?? "")) FindReset();
            // 실기 결함 후보 2: only a member that can tell now holds the place (watched, or the fixed line with the upper LLM off);
            // one that cannot leaves it owed for the next sighting by one that can
            if (!AIRareFinds.TryTake(told, (int)id, tile, isNew, Watching || AITestControl.UpperOff)) return;   // told, being told, near, or owed for later
            var key = ((int)id, tile.x, tile.y);
            // 재검수 N5: the words are made before the key goes on its way; a failure gives the place back (owed), never stuck as telling
            try
            {
                var b = AIBase.WorldBase();
                string name = id.ToString();
                string fact = AIRareFinds.SeenFact(name, (int)id, tile, size, b.set, new int2(b.x, b.y)), say = AIRareFinds.SeenSay(name, tile, b.set, new int2(b.x, b.y));
                s._findKeys.World = w ?? "";
                s._findKeys.Queue.Add(key);
                FindQueue(fact, say);
            }
            catch (Exception e) { s._findKeys.Queue.Remove(key); told.Drop(new[] { key }); AIPlayerSpikeMod.LogError("planner: rare find tell failed (the place stays owed)", e); }
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: rare find tell failed", e); }
    }

    // BreakSkill (OnRoute, a TellOnly object broken on a dug way): told each time, whatever was told before; tile: its base tile
    // (the one the first sighting names, 검수 사소 3)
    internal static void FindGot(ObjectID id, int2 tile, string diff, bool droppedNear)
    {
        try
        {
            string name = id.ToString();
            string gain = AIRareFinds.GainText(diff, ItemKo);   // the gains by their Korean names (the fixed line and the fact alike)
            FindQueue(AIRareFinds.GotFact(name, (int)id, tile, gain, droppedNear), AIRareFinds.GotSay(name, tile, gain, droppedNear));
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: rare find got tell failed", e); }
    }

    // an item's Korean name: the game's localization (as AIBaseWidenDoorRun.Ko), the base plan's name table, else the ObjectID name
    private static string ItemKo(string item)
    {
        try { string t = I2.Loc.LocalizationManager.GetTranslation("Items/" + item, overrideLanguage: "Korean"); if (!string.IsNullOrEmpty(t)) return t; } catch { }
        string g = AIRareFinds.GiveKoOf(item);   // 재검수 N3: GiantMushroom2 · AmberLarva2 · CrystalMeteorShard, never shown by the inner name
        if (g != null) return g;
        string n = AIBasePlanAsk.NameOf(item);
        return string.IsNullOrEmpty(n) ? item : n;
    }
    private static void FindQueue(string fact, string say)
    {
        var s = S;
        if (s._findQ.Count == 0) s._findFirstAt = Time.realtimeSinceStartup;
        s._findQ.Add(fact); s._findSayQ.Add(say);
        AIPlayerSpikeMod.Log($"PLANNER: rare_find queued: {fact}");
    }

    // every tick (Core AIRareFinds.Next): after the bundle window (or a full bundle), outside a fight — the words go to the next
    // report (not dropped while nobody watches: they ride the next report), or with the upper LLM off are said as a fixed line
    private static void TickFinds(World server, Entity player, float now)
    {
        var s = S;
        bool watching = Watching;
        // 실기 결함 후보 2 (안전판): words kept for the next report while nobody watches go back after a minute — the places owed
        // again, so a member that can report takes them (a dug-way fact waiting with them goes too)
        if (s._findKeys.Alert.Count > 0 && !watching && !AITestControl.UpperOff) { if (s._findHoldSince < 0f) s._findHoldSince = now; } else s._findHoldSince = -1f;
        if (AIRareFinds.HoldRelease(watching, AITestControl.UpperOff, s._findHoldSince, now))
        {
            var keys = new List<(int id, int x, int y)>(s._findKeys.Alert); s._findKeys.Alert.Clear();
            FindToldOf(s._findKeys.World ?? AIPlayerSpikeMod.WorldId).Drop(keys);
            s.FindAlert.ReplacePending(null); s._findHoldSince = -1f;
            AIPlayerSpikeMod.Log($"PLANNER: rare_find words waited {AIRareFinds.HoldReleaseSecs:F0}s with nobody watching; {keys.Count} place(s) owed again for a member that can tell");
        }
        var step = AIRareFinds.Next(s._findQ.Count, s._findFirstAt, now, AIBrain.InCombatNow, AITestControl.UpperOff, watching);
        if (step == AIRareFinds.TellStep.None || step == AIRareFinds.TellStep.Wait) return;
        if (step == AIRareFinds.TellStep.Combat)
        {
            if (!s._findWaitLogged) { s._findWaitLogged = true; AIPlayerSpikeMod.Log("PLANNER: rare_find waits for the fight to end"); }
            return;
        }
        s._findWaitLogged = false;
        string text = AIRareFinds.Bundle(s._findQ), say = AIRareFinds.Bundle(s._findSayQ);
        s._findQ.Clear(); s._findSayQ.Clear(); s._findFirstAt = -1f;
        if (step == AIRareFinds.TellStep.Say)
        {
            SayFor(AIAgent.Cur, say);
            AIPlayerSpikeMod.Log($"PLANNER: rare_find said as a fixed line (TEST-ONLY upper off): {say}");
            FindTold(s._findKeys.TakeQueue());   // said: told
            return;
        }
        s.FindAlert.Add(text); s._findKeys.ToAlert();
        if (step == AIRareFinds.TellStep.Keep) { AIPlayerSpikeMod.Log($"PLANNER: rare_find not reported now (not watching); it goes with the next report: {text}"); return; }
        AIPlayerSpikeMod.Log($"PLANNER: rare_find trigger: {text}{(_req != null ? $" (report #{_reqReport} on the way; this one waits)" : "")}");
        Report(server, player, "rare_find");
    }
    internal static string TakeFindAlert() { S._findKeys.Take(); return S.FindAlert.Take(); }   // the keys ride with the words (검수 중요 3)

    // ---- 실행층 정비 ① P3 "건넬 것 먼저" (design 1-제작건네기-설계.md 5-4, 검수 C3; Core/AIPlanSalvage). Only with
    // AITestSwitches.CraftScript: with craftscript.off TrySalvage returns false at once and nothing below runs.
    // The three stops (a failed step, a step that cannot start, a goal cleared outside the plan) first give, of the steps
    // left, those whose item is in the bag and whose recipient is in view — each as a goal of the plan's own source, one by
    // one — and then stop and report once as before. The host's /ai goal and a hold answer stop the plan as they did.

    private static string WithKept(string ev, string kept) => kept == null ? ev : ev + ". " + kept;

    // ---- 실행층 정비 ① 커밋 7 (design 5-6): the steps a set answer left out of the original plan, as a fact (Core/AIPlanDropped)
    internal sealed class DropView { public List<PlanStep> O; public HashSet<PlanStep> ByCode; public List<PlanStep> N; public string From, HostGoal, Progress; public PlanStep Running; public bool Salvaging; }
    private static DropView DropSnapshot(List<PlanStep> steps)
    {
        var v = new DropView { N = new List<PlanStep>(steps), ByCode = new HashSet<PlanStep>(S.Plan.ByCode), Salvaging = S.Plan.Salvaging };
        if (v.Salvaging) return v;
        var g = AIBrain.Goal;
        if (S.Plan.Active)
        {
            v.From = AIPlanDropped.FromPlan; v.O = new List<PlanStep>();
            if (S.Plan.Paused == null && S.Plan.Current != null) { v.O.Add(S.Plan.Current); v.Running = S.Plan.Current; }
            v.O.AddRange(S.Plan.Rest());
            if (AITestSwitches.ChestSortActive) { v.O = S.Plan.RouteBack(v.O); if (v.Running != null) v.Running = S.Plan.RouteOriginStep(v.Running); }   // 상자분류정리 K5 재검수 B'6: the LLM's store step, not its route steps
            // a running smelt · take · give · store · drop step's progress (gather · craft: recent_ended, goalcount)
            try
            {
                if (v.Running != null && g.IsReal && S.Plan.Owns(g.source))
                {
                    if (g.kind == GoalKind.Smelt) { AISmelt.StepProgress(out int put, out int got); v.Progress = g.mode == "put" ? $"{put}개분 넣음" : $"{got}개 꺼냄"; }
                    else if (g.kind == GoalKind.Take || g.kind == GoalKind.Give || g.kind == GoalKind.Store || g.kind == GoalKind.Drop)
                    { int n = AIInventory.MovedForGoal(g); v.Progress = $"{n}개 {(g.kind == GoalKind.Take ? "꺼냄" : g.kind == GoalKind.Give ? "건넴" : g.kind == GoalKind.Store ? "넣음" : "내려놓음")}"; }
                }
            }
            catch (Exception e) { AIPlayerSpikeMod.LogError("planner: dropped step progress failed", e); }
        }
        else if (g.IsReal && GoalSource.IsHost(g.source))
        {
            string d = g.kind == GoalKind.Grave ? "recover_grave" : g.kind == GoalKind.Maintenance ? "maintain" : g.kind.ToString().ToLowerInvariant();
            v.From = AIPlanDropped.FromHostGoal; v.HostGoal = g.Text;
            v.O = new List<PlanStep> { new PlanStep(d, g.item == ObjectID.None ? null : g.item.ToString(), g.count, g.where, mode: g.mode) };
        }
        else if (S.Plan.StoppedAt != null && ReferenceEquals(S._p3StoppedAt, S.Plan.StoppedAt))
        {
            v.From = AIPlanDropped.FromStopped; v.O = new List<PlanStep> { S.Plan.StoppedAt };
            if (S.Plan.StoppedRest != null) v.O.AddRange(S.Plan.StoppedRest);
            if (AITestSwitches.ChestSortActive) v.O = S.Plan.RouteBack(v.O);   // 상자분류정리 K5 재검수 B'6
        }
        return v;
    }
    private static void DropNote(DropView v, int cut, string src)
    {
        if (v.Salvaging || v.O == null)
        {
            // giving first (지킬 것 10: not counted, the earlier one cleared) / nothing to compare with: a new set counts again
            if (S.PlanDrop.Has) AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: plan_dropped cleared after report #{_reqReport} (new set)");
            S.PlanDrop.Clear();
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: dropped by set: none{(v.Salvaging ? " (was giving first: not counted)" : "")}");
            return;
        }
        var dropped = AIPlanDropped.DroppedBySet(v.O, v.ByCode, v.N, cut, out int codeSkipped, out int cutSkipped);
        var texts = dropped.ConvertAll(x => x.Text + (ReferenceEquals(x, v.Running) && v.Progress != null ? $" ({v.Progress})" : ""));
        if (texts.Count == 0)
        {
            S.PlanDrop.Clear();
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: dropped by set: none (from {v.From}) code-steps-skipped={codeSkipped} cut-tail-skipped={cutSkipped}");
            return;
        }
        S.PlanDrop.Set(v.From, _reqReport, texts, src);
        AddEvent(AIPlanDropped.EventText(v.From, texts, v.HostGoal), true);
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: dropped by set: {string.Join(" → ", texts)} (from {v.From.Replace('_', ' ')}) code-steps-skipped={codeSkipped} cut-tail-skipped={cutSkipped}");
    }
    // ---- 실행층 정비 ① 커밋 8 (design 5-7): the time a plan stands beside a smelting station, as a fact (Core/AIPlanSmeltWait)
    private static void SmeltWaitNote(World server, Entity player, List<PlanStep> steps)
    {
        List<SmeltWait> waits;
        try
        {
            waits = AIPlanSmeltWait.Waits(steps,
                (st, o) => AISmelt.WaitFacts(server, player, st, o, out float sec, out _, out _, out _) ? sec : 0f,
                (st, o) => AISmelt.WaitFacts(server, player, st, o, out _, out float left, out int coming, out _) ? (left, coming) : (0f, 0),
                (st, o) => AISmelt.WaitFacts(server, player, st, o, out _, out _, out _, out int outNow) ? outNow : 0,
                st => GatherNeed(server, player, st));   // a gather between: 0 s when it has nothing to add (total, NeedToAdd 0)
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: smelt wait failed", e); return; }
        foreach (var w in waits)
        {
            if (w.W < 0f) { AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: {w.Line} filled({w.NotCounted})"); continue; }
            string ev = AIPlanSmeltWait.EventText(w, CanDoNow(server, player, steps.GetRange(w.TakeIndex + 1, steps.Count - w.TakeIndex - 1), w.Output));
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: {w.Line} {(ev != null ? "told" : $"under {AIPlanSmeltWait.TellSeconds:F0}s")}");
            if (ev != null) AddEvent(ev, true);
        }
    }
    // what the plan's later craft steps can do now with the bag (the bag now): "가방 CopperBar 10 — craft CopperHelm 1 가능(CopperBar 6)"
    private static string CanDoNow(World server, Entity player, List<PlanStep> later, string output)
    {
        try
        {
            var inv = AIBody.InventoryCounts(server, player);
            Enum.TryParse(output ?? "", out ObjectID outId); inv.TryGetValue(outId, out int bagOut);
            // 검수 반영 5: counted in order on one bag (AIPlanSmeltWait.CanDoText)
            var crafts = new List<(string, IList<(string, int)>)>(); var bag = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in inv) bag[kv.Key.ToString()] = kv.Value;
            foreach (var st in later)
            {
                if (st == null || st.Do != "craft" || !Enum.TryParse(st.Item ?? "", out ObjectID it)) continue;
                var m = AICraft.Materials(server, player, it, Math.Max(1, st.Count));
                crafts.Add(($"{st.Do} {st.Item} {Math.Max(1, st.Count)}", m.ConvertAll(x => (x.id.ToString(), x.need))));
            }
            return AIPlanSmeltWait.CanDoText(output, bagOut, crafts, bag);
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: can-do-now failed", e); return ""; }
    }
    // the take step's wait: 제작 Celeris K1 (AIPlanner.CraftAsk.cs TickSmeltWait) — the upper LLM call that stood here (TakeText) is gone
    // the report's plan_dropped (null: the key is left out); the owner plan still running or giving first keeps it alive
    internal static string DroppedForReport(int reportId, Func<string, string> esc) => S.PlanDrop.ForReport(reportId, esc, S.PlanDrop.Owner != null && S.Plan.Source == S.PlanDrop.Owner && (S.Plan.Active || S.Plan.Salvaging));

    // 실행층 정비 ① 커밋 6 (design 4장): a plan stopped (after its gives first) and the stop is reported — while the answer is
    // awaited the character does the idle work, with no goal (4-0): inside the base the gives left whose recipient comes into
    // view, outside a visible ore (AIBrain.IdleInCharge picks it). A set or hold answer ends it (Apply), so do a new goal,
    // /ai stop and a reset. Only with craftscript on.
    internal static IdleWorkState Idle => S.Idle;
    internal static bool PlanActive => S.Plan.Active;
    private static void IdleStart(World server, Entity player, string why, bool afterDone = false)
    {
        if (!AITestSwitches.CraftScript) return;
        if (!afterDone) S._p3StoppedAt = S.Plan.StoppedAt;   // 커밋 7: a stop by the give-first path (O case 3 of 5-6)   // A2: a well-ended plan is no stop
        // 사용자 플레이 3 A (2부: the host's chat runs every member with auto off — no IDLE line, the decision model picked 25 times
        // out of a fight while an answer was awaited): the idle work runs whatever the mode. 검수 반영 13 had it wait for auto on
        // because with auto off nothing asked again after a keep answer (no periodic look); Watching counts the idle work now,
        // and the stop itself is reported whatever the mode (the plan's goals carry its source).
        if (S.Plan.Active || AIBrain.Goal.IsReal) return;
        var gives = new List<IdleGive>();
        void Add(PlanStep st)
        {
            if (st == null || st.Do != "give" || string.IsNullOrEmpty(st.Item)) return;
            // 실기 6 K9b · 검수 G5: a give whose item this plan (its step or its give-first) left on the floor unreceived is not given
            // again by the idle work (the report says where it lies); the record is this plan's (StoppedSource), not the last bag goal's
            if (AIInventory.FloorLeftItem(S.Plan.StoppedSource, st.Item)) { AIPlayerSpikeMod.Log($"IDLE {AIAgent.Cur.Name}: give {st.Item} {st.Count} -> {st.Where} not taken up (left on the floor in its step)"); return; }
            // 사용자 플레이 3 G: an item some plan left on the floor that came back by itself (this plan did not take it up) — not put down again
            if (FloorAgain(server, player, S.Plan.StoppedDone, st.Item)) { AIPlayerSpikeMod.Log($"IDLE {AIAgent.Cur.Name}: give {st.Item} {st.Count} -> {st.Where} not taken up (a plan left it on the floor and it came back)"); return; }
            // K1 실기 결함 1 (l2b2 t=1425.6): the give-first kept it — what is in the bag was there before the plan (not made by it)
            if (S._salvNotMade.Contains(st)) { AIPlayerSpikeMod.Log($"IDLE {AIAgent.Cur.Name}: give {st.Item} {st.Count} -> {st.Where} not taken up (the give-first kept it: {AIPlanQueue.NotMadeHead})"); return; }
            gives.Add(new IdleGive { Item = st.Item, Count = st.Count > 0 ? st.Count : 1, Recipient = st.Where ?? "host" });
        }
        if (!afterDone) { Add(S.Plan.StoppedAt); if (S.Plan.StoppedRest != null) foreach (var st in S.Plan.StoppedRest) Add(st); }
        BagTidyIdleStart();   // 안 쓰는 물건 정리 X2: the host's stop released, ⑥ closed, T3 keeps the stopped plan's rest
        S.Idle.Start(why, Time.realtimeSinceStartup, gives, S._lastShortRaw);   // 커밋 5: the raw materials P1 found short go first outside the base
        AIShare.IdleWorkNow = IdleNowText;   // 공용생활 §11: team.members.now "대기 작업: …" (read in each member's own scope)
        AIPlayerSpikeMod.Log(afterDone ? $"IDLE {AIAgent.Cur.Name}: ended well with auto off — the idle work goes on, watched (the end report first, then the periodic look)" : $"IDLE {AIAgent.Cur.Name}: the answer to the stop is awaited with the idle work (no goal); gives left: {S.Idle.GivesText()}");
        AIBrain.IdleWake();   // 실기 6 K9: the first pick at once (the brain's idle gate lets the idle work's builds through)
    }

    // 사용자 플레이 3 G: the item was left on the floor unreceived by a plan's give (or the idle work's) within FloorLeftLog.AgainSeconds and
    // is in the bag again, and the plan's own done steps did not take it up (AIPlanQueue.Produces): the give-first, the idle work and a
    // plan's give step (the ① rules, AIBrain) do not put it down again
    internal static bool FloorAgain(World server, Entity player, IEnumerable<PlanStep> done, string item)
    {
        if (!AITestSwitches.CraftScript || string.IsNullOrEmpty(item) || AIPlanQueue.Produces(done, item) || !AIBrain.TryItemPublic(item, out ObjectID id, out _)) return false;
        if (AIPlanRules.IsHostTrigger(S.PlanTrigger)) return false;   // 검수 반영 2: the host asked again in chat (the plan answered host_said / host_goal)
        return AIInventory.FloorCameBack(server, player, id.ToString(), Time.realtimeSinceStartup);
    }
    internal static List<PlanStep> PlanDoneSteps => S.Plan.Done();
    internal static bool PlanOwns(string source) => S.Plan.Owns(source);

    // The bag (main inventory, as AIInventory.CheckGoal counts a give) of the items the given steps give.
    private static Dictionary<string, int> SalvageBag(World server, Entity player, List<PlanStep> steps)
    {
        var bag = new Dictionary<string, int>();
        foreach (var st in steps)
            if (st.Do == AIPlanQueue.GiveWire && !string.IsNullOrEmpty(st.Item) && !bag.ContainsKey(st.Item))
                bag[st.Item] = AIBrain.TryItemPublic(st.Item, out ObjectID id, out _) ? Math.Max(0, AIInventory.Available(server, player, id) - OwedOf(st.Item)) : 0;   // 공용생활 N3: what I owe others is not given first
        return bag;
    }

    // True: the gives first run now and the stop waits for them (SalvageFinish does the instruction note, the event, the
    // last goal and the report). False: the caller stops as before — the switch is off, the plan gives first already,
    // another goal runs, or there is nothing to give; kept is then the words for what stays in the bag (null: none, and
    // always null with the switch off).
    private static bool TrySalvage(World server, Entity player, string stopWhy, string trigger, string ev, string orderNote, string goalText, string goalWhy, out string kept)
    {
        kept = null;
        if (!AITestSwitches.CraftScript || !S.Plan.Active || S.Plan.Salvaging || AIBrain.Goal.IsReal) return false;
        var rest = S.Plan.Rest(); var done = S.Plan.Done();
        // 사용자 플레이 3 G (1부 1215.5): what a plan left on the floor and came back into the bag by itself is kept, not put down again
        var gives = AIPlanQueue.Salvage(rest, SalvageBag(server, player, rest), to => AIInventory.RecipientVisible(server, player, to),
            to => AIPlanQueue.RecipientKey(AIInventory.RecipientName(server, player, to)), item => FloorAgain(server, player, done, item),
            S.Plan.Current, done, S.Plan.BagAtSet);   // 제작쪽 실기결함 3 · 검수 1 B1: a give whose item a step not done was to make gives only what the plan added
        foreach (var g in gives)
        {
            g.Name = AIInventory.RecipientName(server, player, g.To);
            if (g.Outcome != SalvageOutcome.Pending) AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: {g.Line}");
        }
        S._salvNotMade.Clear(); foreach (var k in AIPlanQueue.IdleKeeps(gives)) S._salvNotMade.Add(k);   // K1 실기 결함 1: the idle work after this stop leaves them too
        if (!S.Plan.BeginSalvage(stopWhy, gives)) { kept = AIPlanQueue.SalvageSummary(gives); return false; }
        S._salvTrigger = trigger; S._salvEvent = ev; S._salvOrderNote = orderNote; S._salvGoalText = goalText; S._salvGoalWhy = goalWhy; S._salvGoal = null;
        S._salvStopAt = Time.realtimeSinceStartup;   // 검수 1 작은 것 11: the report's last goal ended when the step stopped
        S._planNext = true;   // the first give starts on the next tick, like a next step
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} stops ({Trim(stopWhy, 120)}); gives first: {gives.FindAll(g => g.Outcome == SalvageOutcome.Pending).Count} of {gives.Count} give step(s)");
        return true;
    }

    // The next give first (from Tick, like StartNextStep), or the stop when none is left (AIPlanQueue.Advance: recipient in
    // view, item in the bag, the give goal check; another goal running leaves the rest in the bag).
    private static void SalvageNext(World server, Entity player, float now)
    {
        if (AIDetonate.LockedFor(AIAgent.Cur)) { S._planNext = true; return; }   // 시한 잠금(폭발 벽 2차 4-1 아): the next give waits like a step (StartNextStep)
        var ended = new List<SalvageGive>();
        var g = S.Plan.Advance(x => AIInventory.RecipientVisible(server, player, x.To), x => SalvageHave(server, player, x),
            x => CheckGoal(server, player, x.Step.Do, x.Item, x.Count, x.Step.Where, x.Step.Keep, x.Step.Slot, x.Step.Mode, x.Step.Second, x.Step.MaxCount, x.Step.MaxOrder),
            AIBrain.Goal.IsReal, ended);
        foreach (var p in ended) AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: {p.Line}");
        if (g == null) { SalvageFinish(server, player, now, null, false); return; }
        var st = g.Step;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: salvage give {g.Item} {g.Count} -> {g.Who} starts");
        SetGoalFrom(server, player, st.Do, g.Item, g.Count, S.Plan.Source, st.Where, st.Keep, st.Slot, st.Mode, st.Second, st.MaxCount, st.MaxOrder);
        S._salvGoal = AIGoals.Goal; S._salvAt = now; S._salvUnseenAt = -1f;
    }

    private static int SalvageHave(World server, Entity player, SalvageGive g)
        => AIBrain.TryItemPublic(g.Item, out ObjectID id, out _) ? AIInventory.Available(server, player, id, g.Step.Slot) : 0;

    // The give running first ended (its goal ended, was cleared outside the plan, or SalvageWatch ended it): the next one
    // goes on the next tick. A give not done whose recipient is out of view now passes over the rest of theirs.
    private static void SalvageGoalEnded(World server, Entity player, SalvageOutcome outcome, string why)
    {
        var g = S.Plan.SalvageNow;
        S._salvGoal = null;
        if (g != null)
        {
            // 반영 확인 1: the rest of the recipient's gives are passed over only when they have been out of view UnseenSeconds
            bool gone = outcome != SalvageOutcome.Given && !AIInventory.RecipientVisible(server, player, g.To) && S._salvUnseenAt >= 0f && Time.realtimeSinceStartup - S._salvUnseenAt >= AIPlanQueue.UnseenSeconds;
            S.Plan.SalvageEnded(outcome, why, gone);
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: {g.Line}");
        }
        S._planNext = true;
    }

    // Each tick a give first runs (AIPlanQueue.WatchEnd): the skill noted the floor -> floor; after the drop the skill's
    // receipt limit decides; the recipient out of view for UnseenSeconds or the bag empty -> the next one; otherwise at most
    // AIPlanQueue.SalvageStepSeconds (it goes through the decision model and the bag menu). Not cut in a close fight.
    private static void SalvageWatch(World server, Entity player, float now)
    {
        var g = S.Plan.SalvageNow;
        var goal = S._salvGoal;
        if (g == null || goal == null || !ReferenceEquals(AIGoals.Goal, goal)) return;
        // 반영 확인 1: how long the recipient has been out of view (a corner passed for a tick is not "gone")
        if (AIInventory.RecipientVisible(server, player, g.To)) S._salvUnseenAt = -1f; else if (S._salvUnseenAt < 0f) S._salvUnseenAt = now;
        float unseenFor = S._salvUnseenAt < 0f ? 0f : now - S._salvUnseenAt;
        if (!AIPlanQueue.WatchEnd(AIInventory.Delivered(goal), AIInventory.FloorLeft(goal) != null, AIBrain.InCombatNow, AIInventory.DropSent(goal),
            unseenFor, SalvageHave(server, player, g), now - S._salvAt, out var outcome, out string why)) return;
        AIGoals.ClearGoal(new GoalEnd("건넬 것 먼저: " + (outcome == SalvageOutcome.Floor ? "바닥에 둠" : why), "cancelled"));
        AIBody.Stop(server, player, now, "건넬 것 먼저: 다음 건네기", true);
        SalvageGoalEnded(server, player, outcome, why);
    }

    // The give skill asks: is this goal a give run first (only then its time limits hold, HEAD decision 2026-11-12)?
    internal static bool SalvagingGoal(AIGoal g) => g != null && S.Plan.Salvaging && ReferenceEquals(S._salvGoal, g);
    // 반영 확인 3: the give-first's give and its recipient out of view for less than UnseenSeconds (or not yet noted): the ① rules wait
    internal static bool SalvageUnseenGrace(float now) => SalvagingGoal(AIGoals.Goal) && (S._salvUnseenAt < 0f || now - S._salvUnseenAt < AIPlanQueue.UnseenSeconds);

    // 검수 1 실기 전 1: an answer that replaces or stops the plan (set, a stopping hold), a host /ai goal or /ai stop while the
    // plan gives first: the stop is done now, before that answer or command is applied — the plan stops where it would
    // have, the instructions it carried are stuck (막힘), the stop's event goes with the gives so far, and the stop's own
    // report waits as the next report (queue; /ai stop: none, being a stop itself). Nothing while not giving first.
    private static void SalvageCut(string why, bool queue)
    {
        if (!S.Plan.Salvaging) return;
        SalvageFinish(null, Entity.Null, Time.realtimeSinceStartup, why ?? "건넬 것 먼저를 멈춤", queue);
    }

    // The gives first are done (cutWhy null) or cut (SalvageCut): the plan stops where it would have, the carried
    // instructions are stuck (막힘) and the stop is told once, its event naming what was given and what stays in the bag.
    // Done: the stop's report goes now. Cut: it goes as the next report when queue (under the more urgent trigger when one waits).
    private static void SalvageFinish(World server, Entity player, float now, string cutWhy, bool queue)
    {
        string planSource = S.Plan.Source, trigger = S._salvTrigger ?? "plan_step_failed";
        // 검수 1 작은 것 5: a floor the skill noted in the tick of the cut is the floor, not the bag
        if (cutWhy != null && S.Plan.SalvageNow != null && AIInventory.FloorLeft(S._salvGoal) != null) S.Plan.SalvageEnded(SalvageOutcome.Floor, "수령 확인 안 됨", false);
        string sum = cutWhy == null ? S.Plan.FinishSalvage() : S.Plan.CutSalvage(cutWhy);
        S._salvGoal = null;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: gives first {(cutWhy == null ? "done" : $"cut ({cutWhy})")}; the plan stops ({trigger}){(sum != null ? ": " + sum : "")}");
        S.Orders.GoalEnded(planSource, false, S._salvOrderNote ?? "", OnOrderChanged);
        AddEvent(WithKept(S._salvEvent ?? "계획이 멈춤", sum), true);
        if (S._salvGoalText != null) { _lastGoalText = S._salvGoalText; _lastWhy = S._salvGoalWhy; _lastSource = planSource; S._lastGoalAt = S._salvStopAt; }
        S._salvTrigger = S._salvEvent = S._salvOrderNote = S._salvGoalText = S._salvGoalWhy = null;
        if (cutWhy == null) { IdleStart(server, player, S.Plan.StoppedWhy ?? "계획이 멈춤"); if (_pendingTrigger == trigger) _pendingTrigger = null; Report(server, player, trigger); return; }   // 커밋 5: a stop report already queued (SalvageCut, a received plan's step 1) goes once   // 실행층 정비 ① 커밋 6: the idle work while the answer is awaited
        if (!queue) return;
        if (_pendingTrigger == null) { _pendingTrigger = trigger; if (_retryAt < now) _retryAt = now; }
        else if (PlanInbox.Priority(trigger) > PlanInbox.Priority(_pendingTrigger)) _pendingTrigger = trigger;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: the stop's report ({trigger}) goes next (waiting '{_pendingTrigger}')");
    }

    // ------------------------------------------------------------------ report

    // The report JSON is built in AIPlanReport (refactor S4); the planner decides when to send it.
    private static string ReportJson(World server, Entity player, string trigger, out int reportId) => AIPlanReport.ReportJson(server, player, trigger, out reportId);

    public static bool ReplanPending => _req != null || _pendingTrigger != null;
    // 제련 겹침 (검수 중1): nothing waits but (maybe) a smelt_overlap — the lowest kind with periodic: a trigger that goes only when nothing
    // waits goes over it (the overlap words ride on that report), so a smelt_overlap not sent after its count never takes another along
    private static bool PendingFree => _pendingTrigger == null || _pendingTrigger == SmeltOverlap.Trigger;
    // 2026-11-09 공용 자원 반영: the steps after the running one of the plan the current goal belongs to (AISmelt's
    // keep-or-store words after a take); empty when the goal is not a plan step.
    public static List<PlanStep> PlanRest() => S.Plan.Owns(AIGoals.Goal?.source) ? S.Plan.Rest() : new List<PlanStep>();
    public static void RequestReplan(World server, Entity player, string reason)
    {
        AddEvent(reason, true);
        if (_req != null) { if (PendingFree) _pendingTrigger = "action_replan"; return; }
        if (!PendingFree) return;
        Report(server, player, "action_replan");
    }

    // TEST ONLY (AITestControl /ai hold): the report on the way is dropped; its trigger waits and goes after the release.
    // A host report keeps the host's words new for the report that goes again (B2, as the 409/AskAgain/KeepForRetry
    // paths), and the waiting trigger is the more urgent of the two (PlanInbox.Priority: host > others > periodic).
    internal static void DropRequestForHold(string why)
    {
        if (_req == null) return;
        try { _req.Abort(); _req.Dispose(); } catch { }
        _req = null;
        Dropped++;
        AlertsSettled(false);   // 실기 D8: the report cut by the hold gives its gear/smelt words back
        BagTidyAnswerEnd(_reqReport, false);   // 안 쓰는 물건 정리 고침 1 (하-1): its tidy_ask lines back
        if (AIPlanRules.IsHostTrigger(_reqTrigger)) S._chatSeen = S._reqChatSeenBefore;
        HoldTrigger(_reqTrigger);
        AIPlayerSpikeMod.Log($"PLANNER: request dropped ({why}); trigger '{_pendingTrigger}' waits for the release");
    }

    // TEST ONLY (AITestControl /ai upper off, 치트모드-전투보완 4): the report on the way is dropped as the hold does, but
    // nothing waits for later — reports of the off time are thrown away. True when a request was dropped.
    internal static bool DropRequestForUpperOff()
    {
        if (_req == null) return false;
        try { _req.Abort(); _req.Dispose(); } catch { }
        _req = null;
        Dropped++;
        AlertsSettled(false);
        BagTidyAnswerEnd(_reqReport, false);   // 안 쓰는 물건 정리 고침 1 (하-1): its tidy_ask lines back
        // 검수 반영 5: the host's words that report carried are thrown away with it — they stay "seen" (not put back as
        // new, unlike the hold) and the instruction still waiting for its answer is dropped
        if (AIPlanRules.IsHostTrigger(_reqTrigger)) DropHostWordsForUpperOff($"request '{_reqTrigger}' cut");
        AIPlayerSpikeMod.Log($"PLANNER: request dropped (TEST-ONLY upper off); trigger '{_reqTrigger}' is not sent again");
        return true;
    }

    // TEST ONLY /ai upper off (검수 반영 5): the host's unanswered instructions (받음) leave the list, so no report after
    // the switch is on again carries them.
    private static void DropHostWordsForUpperOff(string why)
    {
        // 재검수 R4: the host is told in the chat too (before, only the words said while it was off were told)
        int n = S.Orders.DropReceived(o => AIPlayerSpikeMod.Log($"TEST-ONLY upper off: host instruction #{o.Id} '{Trim(o.Text, 100)}' dropped ({why})"));
        if (n > 0) AIPlayerSpikeMod.Reply($"[시험용] {AIAgent.Cur.Name}: 위쪽 LLM이 꺼져, 답을 못 받은 호스트 지시 {n}개를 전하지 않고 버림. 켠 뒤 다시 말해 주세요");
    }

    // TEST ONLY /ai upper on (AITestControl.SetUpper, per member): what was said and what happened while it was off is
    // not new for the first report after it.
    internal static void ForgetUpperOffTime()
    {
        S.Failures.Clear();
        S._chatSeen = Chat.LastSeq;
        _events.Clear();
    }

    // TEST ONLY /ai hold: keep the more urgent of the waiting trigger and this one.
    private static void HoldTrigger(string trigger)
    {
        if (trigger == null) return;
        if (_pendingTrigger == null || PlanInbox.Priority(trigger) >= PlanInbox.Priority(_pendingTrigger)) _pendingTrigger = trigger;
    }

    // 3-지연.md: timed for the frame profiler (AIFrameProf): building and sending the upper-LLM report in the game
    private static void Report(World server, Entity player, string trigger)
    { RouteFlushIdle(); using (AIFrameProf.S("planner.report")) ReportImpl(server, player, trigger); }   // 상자분류정리 K5 검수 F1: the store lines told go with this report unless the plan still waits for one (off: nothing)
    private static void ReportImpl(World server, Entity player, string trigger)
    {
        // TEST ONLY /ai hold: no upper-model call; the more urgent trigger waits and goes after the release (a host
        // report is not replaced by a later fight_end or periodic). Every report path (auto_on, host_said, host_goal,
        // goal end, back_up, fight_end, action_replan, plan_step_failed, periodic, retry) comes through here.
        // TEST ONLY /ai upper off (치트모드-전투보완 4): no upper-model call and nothing kept — the report and the events
        // it would have carried are dropped (the periodic look counts from now, so it is not asked every frame).
        if (AITestControl.UpperOff)
        {
            S.Failures.Clear(); _events.Clear(); S._lastPlanAt = Time.realtimeSinceStartup;
            // 검수 반영 5: the talk up to now is not "new" for a later report, and a host report's instruction goes too
            S._chatSeen = Chat.LastSeq;
            // 재검수 R4: only a report of the host's words takes the unanswered instructions with it. A /ai goal of the off
            // time (host_goal) carries no instruction of its own — it dropped the ones from before the switch-off, which
            // stayed when no such goal was set (the same instruction left or stayed by what happened meanwhile).
            if (trigger == "host_said") DropHostWordsForUpperOff($"report '{trigger}' dropped");
            AIPlayerSpikeMod.Log($"TEST-ONLY upper off: report '{trigger}' dropped (no upper-model call)");
            return;
        }
        if (AITestControl.Held) { HoldTrigger(trigger); AIPlayerSpikeMod.Log($"PLANNER: report '{trigger}' held (/ai hold); waiting '{_pendingTrigger}'"); return; }
        // TEST ONLY /ai arena return (재검수 R1): while the return runs (down, coming back up at the core, on the way to the
        // arena) no report goes — the back_up report left from the core spot and its answer came after the member was
        // back at the arena. The more urgent trigger waits as under the hold and goes after the arrival (Tick).
        if (AITestControl.ReturnHoldsReport) { HoldTrigger(trigger); AIPlayerSpikeMod.Log($"PLANNER: report '{trigger}' held (TEST-ONLY arena return on its way); waiting '{_pendingTrigger}'"); return; }
        if (_req != null) { _pendingTrigger = trigger; return; }
        // unavailable for now (limit, bridge down …): keep the newest trigger for the retry time instead of asking again
        if (S._down != null && Time.realtimeSinceStartup < _retryAt) { _pendingTrigger = trigger; AIPlayerSpikeMod.Log($"PLANNER: report '{trigger}' kept for the retry in {_retryAt - Time.realtimeSinceStartup:F0}s ({S._down})"); return; }
        // a report still waiting (a retry time not reached yet) goes with this one, under the more urgent trigger (검수
        // 작은 지적 7: it was sent once more afterwards)
        if (S.Inbox.HasPending)
        {
            string w = S.Inbox.Pending.Kind;
            if (PlanInbox.Priority(w) > PlanInbox.Priority(trigger)) trigger = w;
            S.Inbox.Clear();
        }
        // timed: the report reads the bag, recipes of every station in view, remembered stations and the experience
        // memory in one frame (a 258 ms mod frame of Gemini in the four-player run 2 had no decision preparation behind
        // it; its report #11 was built in that window — measured from now on)
        // 기록쓰기분리 구현 3 (report-stall.md 권고 2·3): this thread's CPU time and the GC collections inside the build too
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
        double cpu0 = AISysProbe.ThreadCpuMs();
        var rsw = System.Diagnostics.Stopwatch.StartNew();
        string report; int rid = 0; float reportMs; string buildExtra;
        try
        {
            report = ReportJson(server, player, trigger, out rid);
            reportMs = (float)rsw.Elapsed.TotalMilliseconds;
            double cpu1 = AISysProbe.ThreadCpuMs();
            buildExtra = AIBuildLap.SentExtra(reportMs, cpu0 < 0 || cpu1 < 0 ? -1 : cpu1 - cpu0, GC.CollectionCount(0) - g0, GC.CollectionCount(1) - g1, GC.CollectionCount(2) - g2, AIPlanReport.Lap.Top(3));
            string body = $"{{\"member\":\"{AIAgent.Cur.Id}\",\"world\":\"{AIPlayerSpikeMod.WorldId}\",\"report_id\":{rid},\"goal_rev\":{AIBrain.GoalRevision},\"report\":{report}}}";
            _reqReport = rid; _reqRev = AIBrain.GoalRevision; _reqTrigger = trigger; _reqStart = Time.realtimeSinceStartup; _reqDowns = AIVitals.Downs;
            S._thinkTold = false;   // 실기 D14: the '생각하는 중' line once for this request
            S._reqGoal = AIGoals.Goal;   // review 막음-1: the step this report shows (its "step" field)
            _req = new UnityWebRequest(BridgeUrl + "/v1/plan", "POST");
            _req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            _req.downloadHandler = new DownloadHandlerBuffer();
            _req.SetRequestHeader("Content-Type", "application/json");
            _req.timeout = 150;   // the bridge answers within 120 s (memory searches included); 150 < the 180 s stale limit
            // 기록쓰기분리 condition 2: sent now when the record writer has written everything posted so far (the goal end, the
            // order / chat events this report speaks of); else held, and Tick sends it once the writer got there
            // 구현 2 (review 3): the barrier also keeps the whole-file writes posted up to now from being overtaken
            S._reqNeed = AIRecords.Writer.Barrier(); S._reqHeldAt = System.Diagnostics.Stopwatch.GetTimestamp();
            S._reqHeld = !AIRecords.Writer.IsDone(S._reqNeed);
            if (!S._reqHeld) { RecordsFailedBefore(rid); _req.SendWebRequest(); }
        }
        catch { S._reqHeld = false; AlertsSettled(false); if (rid > 0) BagTidyAnswerEnd(rid, false); if (_req != null) { _req.Dispose(); _req = null; } throw; }
        Calls++;
        _events.Clear();
        S._lastPlanAt = Time.realtimeSinceStartup;
        S._reqChatSeenBefore = S._chatSeen;
        S._chatSeen = Chat.LastSeq;
        S._reqOrderSeq = S.HostOrderSeq;
        S._reqPlanSource = AIPlanRules.PlanKey(S.Plan.Active, S.Plan.Salvaging, S.Plan.Source);   // 실행층 정비 ① P3 (검수 1): a plan giving first is not the plan that ran
        if (S.Plan.Paused != null && S._pauseReport == 0) S._pauseReport = rid;   // 재실기 N7: its answer ends the wait
        string sentLine = $"PLANNER: report #{rid} sent trigger={trigger} rev={_reqRev} reportChars={report.Length} buildMs={reportMs:F1}{buildExtra}";
        // 구현 2: a held report's line is written when it goes, with how long it waited (Tick)
        if (S._reqHeld) { S._reqSentLine = sentLine; S._reqSentBody = report; }
        else { S._reqSentLine = null; S._reqSentBody = null; AIPlayerSpikeMod.Log($"{sentLine}: {report}"); }
    }

    // 구현 2 (review 2): the record writes before this report that failed for good (after their retries) — the report goes,
    // but the bridge will not find them: said in one RECWRITE line
    private static void RecordsFailedBefore(int rid)
    {
        string f = AIRecords.Writer.FailedBetween(S._reqSentNeed, S._reqNeed);
        S._reqSentNeed = S._reqNeed;
        if (f != null) AIPlayerSpikeMod.Log($"RECWRITE: report #{rid} goes without record writes that failed before it ({f})");
    }

    // ------------------------------------------------------------------ per tick

    public static void Tick(World server, Entity player, float now)
    {
        try { using (AIFrameProf.S("exp")) AIExperience.Tick(server, player, now); } catch (Exception e) { AIPlayerSpikeMod.LogError("exp: tick failed", e); }
        JoinStartTick(server, player, now);   // a join that has settled starts on its own (AIPlanner.JoinStart.cs)
        ShareWalkTick(server, player, now);   // 공용생활 (A4): a plan changed outside this tick (a goal end inserted a deposit) is walked again before AIShare reads it
        if (_health != null && _health.isDone)
        {
            AIPlayerSpikeMod.Log($"PLANNER: health GET {BridgeUrl}/v1/health -> result={_health.result} code={_health.responseCode} error='{_health.error}' body={(_health.downloadHandler?.text ?? "").Substring(0, Math.Min(400, (_health.downloadHandler?.text ?? "").Length))}");
            AIPlayerSpikeMod.Reply($"[시험용] 브리지 health: {_health.result} {_health.responseCode} {_health.error}");
            _health.Dispose(); _health = null;
        }
        // a report waiting or on the way is handled whatever the mode (a mention with auto off, an answer that arrives
        // after the goal ended); new reports only while watching
        PauseSettle(-1, now);   // 재실기 N7: a plan waiting too long for its answer goes on
        // 실행층 정비 ① P3: a give-first cut short (a set / hold answer, /ai goal, /ai stop won): its words go to the next report
        string salvLeft = S.Plan.TakeSalvageLeft();
        if (salvLeft != null) { S._salvGoal = null; AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: salvage cut (the plan was replaced or stopped): {salvLeft}"); AddEvent("건넬 것 먼저를 끝까지 하지 못함: " + salvLeft, true); }
        if (S._planNext && S.Plan.Salvaging) { S._planNext = false; SalvageNext(server, player, now); }   // 실행층 정비 ① P3: the next give first
        if (S._planNext) { S._planNext = false; StartNextStep(server, player, now); }
        ShareWalkTick(server, player, now);   // 공용생활 (A4): the step that just started (and what was put before it) — the same frame AIShare publishes
        // 시한 잠금: a received set's step 1 that waited for the lock starts now (checked like a step that starts)
        if (S._startCurrent && AIPlanLockGate.Tick(AIDetonate.LockedFor(AIAgent.Cur), false, true) == AIPlanLockGate.Go.CurrentStep)
        { S._startCurrent = false; if (S.Plan.Active && !AIBrain.Goal.IsReal) StartCurrentStep(server, player, now); }
        DepositFirstRecheck(server, player, now, "tick");   // 공용 검수 B-2 (impl-6): a press stopped for another's share in the bag — the owed deposit before the running step
        BagTidyTick(server, player, now);   // 안 쓰는 물건 정리 X2: the stash ledger's expiry, the 정리 전용 대기's close / wake
        if (S.Plan.Salvaging) SalvageWatch(server, player, now);   // 실행층 정비 ① P3: a give run first is not left running forever
        // a plan whose goal was cleared outside it (three failed decisions, the cost cap, no API key): stopped like a failed
        // step (재검수 작은 지적 3)
        K3Tick(server, player, now);   // 제작 K3: the blocked end waiting for its way read (one plan a tick), a gather step ended with the plan
        if (AIPlanRules.PlanOrphaned(S.Plan.Active, S._planNext || S._startCurrent || S.Plan.Paused != null, AIBrain.Goal.IsReal, AIBrain.Goal.source, S.Plan.Source) && !K3Waiting)   // 제작 K3: not while the blocked end waits for its way read
        {
            // 실행층 정비 ① P3: a give run first lost its goal outside the plan — the next one goes (no second give-first)
            if (S.Plan.Salvaging) SalvageGoalEnded(server, player, SalvageOutcome.Kept, "목표가 계획 밖에서 지워짐");
            else if (S.Plan.IsFirst(S.Plan.Current) && K1PutBack(server, player, now, "blocked", "목표가 계획 밖에서 지워짐")) { }   // 제작 Celeris K1: a step done first goes back
            else if (AIPlanShare.Soft(S.Plan.KindOf(S.Plan.Current))) SoftSkip(server, player, S.Plan.Current, S.Plan.KindOf(S.Plan.Current), "목표가 계획 밖에서 지워짐");   // 공용생활 큐 R1
            else if (K3Orphaned(server, player)) { }   // 제작 K3 검수 G4: a K3 gather step is passed over to the blocked step (no stop, no give-first)
            else
            {
                string at = S.Plan.Current?.Text ?? "";
                AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step {S.Plan.Index + 1}/{S.Plan.Count} '{at}' lost its goal outside the plan; the rest stops");
                string ev = $"계획 {S.Plan.Index + 1}/{S.Plan.Count}단계에서 멈춤: {at}(목표가 지워짐)";
                // 실행층 정비 ① P3: the gives first; the instruction note and the report wait for them
                if (!TrySalvage(server, player, $"{at}: 목표가 계획 밖에서 지워짐", "plan_step_failed", ev, Trim($"{at}: 목표가 계획 밖에서 지워짐", 120), null, null, out string kept))
                {
                    S.Orders.GoalEnded(S.Plan.Source, false, Trim($"{at}: 목표가 계획 밖에서 지워짐", 120), OnOrderChanged);
                    AddEvent(WithKept(ev, kept), true);
                    S.Plan.Stop($"{at}: 목표가 계획 밖에서 지워짐");
                    IdleStart(server, player, $"{at}: 목표가 계획 밖에서 지워짐");   // 실행층 정비 ① 커밋 6
                    Report(server, player, "plan_step_failed");
                }
            }
        }
        TickGear(server, player, now);
        TickSmelt(server, player, now);
        TickFinds(server, player, now);   // 첫채집 3: rare_find (a TellOnly find first seen / broken on a dug way)
        if (AITestSwitches.CraftScript) TickSmeltBatches(server, player, now);   // 제련 겹침 (2-5 묶음 키): the smelt batches, every 2 s (nothing while its switches are off)
        if (AITestSwitches.CraftScript) TickOverlap(server, player, now);   // 제련 겹침 3-1 ②: my row on the board, my takes' waits again when another member's plan changed
        if (AITestSwitches.CraftScript) TickSmeltWait(server, player, now);   // 실행층 정비 ① 커밋 8 (5-7 2)
        bool watching = Watching;
        if (_req == null)
        {
            // 재실기 N7: a waiting plan_step_unused whose wait already ended (a set replaced the plan, it went on) is not sent
            if (_pendingTrigger != null && AITestControl.ReturnHoldsReport) { }   // 재검수 R1: the waiting report goes after the arena return has arrived
            else if (_pendingTrigger != null && now >= _retryAt) { string t = _pendingTrigger; _pendingTrigger = null; if (t == AIPlanRules.PauseTrigger && S.Plan.Paused == null) AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: {t} not sent (the plan no longer waits)"); else if (t == SmeltOverlap.Trigger && !OverlapSendNow(server, player, now)) { } else Report(server, player, t); }   // 제련 겹침 3-1 ③ ④: counted again as it goes
            // the periodic look (합의 3) while watching; it replaces the old 2-minute re-ask after a hold
            else if (watching && PlanInbox.PeriodicDue(now, S._lastPlanAt, Period, _pendingTrigger != null, S._down != null)) Report(server, player, "periodic");
            return;
        }
        if (S._reqHeld)
        {
            float held = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - S._reqHeldAt) / (double)System.Diagnostics.Stopwatch.Frequency);
            var go = AIRecordGate.Report(AIRecords.Writer.Done, S._reqNeed, held);
            if (go == AIRecordGate.Go.Hold) return;
            S._reqHeld = false;
            AIRecords.Writer.CountHold(held * 1000.0);
            if (go == AIRecordGate.Go.SendLate) AIPlayerSpikeMod.Log($"RECWRITE: report #{_reqReport} sent after {held:F1}s before the record writer reached it (done #{AIRecords.Writer.Done} of #{S._reqNeed}); the bridge may not see its last events yet");
            else RecordsFailedBefore(_reqReport);
            if (S._reqSentLine != null) AIPlayerSpikeMod.Log($"{S._reqSentLine} heldMs={held * 1000f:F1}: {S._reqSentBody}");   // replay.mjs reads this line as before
            S._reqSentLine = null; S._reqSentBody = null;
            _req.SendWebRequest();
            return;
        }
        if (!_req.isDone)
        {
            // 실기 D14: once per request (a time window held on several frames with the same time)
            if (AIPlanRules.ThinkingNotice(now - _reqStart, S._thinkTold)) { S._thinkTold = true; AIPlayerSpikeMod.Reply($"[{AIAgent.Cur.Name}] (다음 할 일을 생각하는 중…)", ChatKind.Status); }
            return;
        }
        var req = _req; _req = null;
        S._lastPlanAt = now;   // the next periodic look counts from the answer
        // the owed plan call (M1) belongs to this answer now; whatever path below ends it, OwedAfter settles it
        S._ansEnded = S._planEndedSource; S._ansOwed = S._owedPlanTrigger; S._ansOwedHandled = false;
        S._planEndedSource = null; S._owedPlanTrigger = null;
        S._ansTaken = false;
        int answered = _reqReport;
        try { using (AIFrameProf.S("planner.answer")) Answer(server, player, now, req); }
        finally { S._ansAbout = null; S._orderAbout = null; OwedAfter(now); AlertsSettled(S._ansTaken); S._ansEnded = null; S._ansOwed = null; S._ansOwedHandled = false; PauseSettle(answered, now); BagTidyAnswerEnd(answered); }   // about first: nothing below may keep it   // 안 쓰는 물건 정리: BagTidyAnswerEnd
    }

    // The answer (or failure) of the report that was on the way.
    private static void Answer(World server, Entity player, float now, UnityWebRequest req)
    {
        float ms = (now - _reqStart);
        string text = req.downloadHandler != null ? req.downloadHandler.text : "";
        var result = req.result; long code = req.responseCode; string err = req.error;
        req.Dispose();
        bool timedOut = result == UnityWebRequest.Result.ConnectionError && code == 0 && (err ?? "").IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0;
        if (result == UnityWebRequest.Result.ConnectionError && code == 0 && !timedOut)
        {
            // bridge down: auto stays on and asks again in 2 minutes (was: auto off for good)
            Failed++;
            AIPlayerSpikeMod.Log($"PLANNER: bridge not reachable ({err}) after {ms:F1}s");
            Down(now, "브리지에 닿지 않음(꺼져 있음?)", 120f, _reqTrigger);
            return;
        }
        // the bridge's reply, read once (AIPlanProtocol: top-level keys, JSON escapes undone; the *Raw values are what
        // the old hand reader gave, e.g. "null" for a JSON null)
        PlanReply reply; using (AIFrameProf.S("pa.parse")) reply = AIPlanProtocol.Read(text);   // 기록쓰기분리 (answer-stall.md 7): planner.answer's parts
        string error = timedOut ? "timeout" : reply.ErrorRaw;
        AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} answer after {ms:F1}s code={code} error={error ?? "none"} body={text.Substring(0, Math.Min(900, text.Length))}");
        // 기억 SQLite B10 (design-v3 3.3 D7): the bridge's note on its memory database read ("[기억] Claude: …"), only when its state
        // changed for this member with the read switch on — shown as a notice (ChatKind.Memsql; the world chat file's line is
        // notice_kind memsql, never read back as heard)
        if (!string.IsNullOrEmpty(reply.MemDbNoteRaw) && reply.MemDbNoteRaw != "null") AIPlayerSpikeMod.Reply(reply.MemDbNoteRaw, ChatKind.Memsql);
        if (code == 409) { if (AIPlanRules.IsHostTrigger(_reqTrigger)) S._chatSeen = S._reqChatSeenBefore; _pendingTrigger = _reqTrigger; _retryAt = now + 5f; return; }
        if (!string.IsNullOrEmpty(error) && error != "null")
        {
            Failed++;
            AIExperience.PlanResult("failed", _reqReport, _reqTrigger, "", "", "", "", error + ": " + reply.DetailRaw, ms, reply.RecallSummaryRaw);
            if (error == "limit" || error == "auth" || error == "login")
            {
                // usage over the bridge's limit (it re-reads usage every 10 min and says retry_after_s), or login/auth
                // that needs a person: auto stays on and asks again later (was: auto off for good)
                float after = error == "limit" && float.TryParse(reply.RetryAfterRaw, out float ra) && ra > 0f ? math.clamp(ra, 120f, 3600f) : 600f;
                Down(now, $"{error}: {reply.DetailRaw}", after, _reqTrigger);
                return;
            }
            if (error == "parse" && !_askedAgain)
            {
                _askedAgain = true; _rejected = "답 형식 오류: " + reply.DetailRaw; AskAgainNow(now); return;
            }
            _tries++;
            if (_tries >= 3) { _tries = 0; Down(now, $"세 번 실패({error})", 300f, _reqTrigger); return; }
            if (KeepForRetry(_reqTrigger, error)) { _pendingTrigger = _reqTrigger; _retryAt = now + (30f * (1 << (_tries - 1))); }
            return;
        }
        _lat.Add(ms);
        _tries = 0;
        if (S._down != null) { AIPlayerSpikeMod.Log($"PLANNER: upper LLM answers again (was: {S._down})"); S._down = null; S._downTold = false; }
        Apply(server, player, now, reply, ms);
    }

    private static void Apply(World server, Entity player, float now, PlanReply reply, float secs)
    {
        AIExpedition.UpperAnswered(_reqReport);   // 3차 실기 재확인 R1: any answer to the report ends a list stall hold
        // the answer object inside the bridge's reply (AIPlanProtocol; JsonUtility leaves nested custom classes empty in
        // mod-compiled code, U.json-fallback)
        PlanAnswerJ a = null;
        var an = reply.Answer;
        S._ansAbout = an?.About;   // cleared when this answer's handling ends (Tick's finally)
        if (an != null)
        {
            a = new PlanAnswerJ { decision = an.Decision, say = AIPlanRules.Text(an.Say), why = AIPlanRules.Text(an.Why), order = AIPlanRules.Text(an.Order), problem = AIPlanRules.Text(an.Problem), orders = an.Orders };
            if (an.HasFor) a.@for = new PlanForJ { report = an.ForReport, goal_rev = an.ForGoalRev };
            if (an.HasGoal) a.goal = new PlanGoalJ { @do = an.GoalDo, item = an.GoalItem, count = an.GoalCount, @where = an.GoalWhere, keep = an.GoalKeep, slot = an.GoalSlot, mode = an.GoalMode, second = an.GoalSecond, max_count = an.GoalMaxCount, max_order = an.GoalMaxOrder };
        }
        // the steps of a set answer: "plan" (합의 3e) or the one "goal"
        List<PlanStep> steps = null;
        if (a != null && a.decision == "set")
        {
            if (an.Plan != null && an.Plan.Count > 0) steps = new List<PlanStep>(an.Plan);
            else if (a.goal != null) steps = new List<PlanStep> { new PlanStep(a.goal.@do, a.goal.item, a.goal.count, a.goal.@where, a.goal.keep, a.goal.slot, a.goal.mode, a.goal.second, a.goal.max_count, a.goal.max_order) { CountIs = an?.GoalCountIs } };   // 목표 수 규칙
        }
        string reject, staleWhy, cutWhy, firstShort; int cut;
        var chestMarks = steps != null ? ChestMarkPlan(server, player, steps) : null;   // 상자분류정리 K3 3-6 1: chest craft / place marks before CheckReason and P1 · P2 (off: nothing)
        if (steps != null) StoreRouteMark(server, player, steps);   // 상자분류정리 K5 4-3-2 1: the stores into the main base marked, their where as written (off: nothing)
        using (AIFrameProf.S("pa.check")) reject = CheckReason(server, player, a, steps, secs, out staleWhy, out cut, out cutWhy, out firstShort);
        // a stale answer (검수 B2): the host's words are never lost — see AIPlanRules.OnStale
        var act = reject == null ? AIPlanRules.OnStale(staleWhy != null, _reqTrigger, a?.decision, S._hostAskedAgain) : StaleAction.Apply;
        // scene replay S0w (설계 3판 5절): the upper answer after this character's last scene (what changed the plan between scenes)
        AISceneLog.EventCur("upper", AIScene.F("report", _reqReport), AIScene.F("trigger", _reqTrigger ?? ""), AIScene.F("decision", a?.decision ?? ""),
            AIScene.F("step", steps == null || steps.Count == 0 ? "" : steps[0].Text), AIScene.F("reject", reject ?? staleWhy ?? ""), AIScene.F("act", act.ToString()), AIScene.F("secs", secs));
        if (reject != null || act == StaleAction.Drop || act == StaleAction.AskAgain)
        {
            string why = reject ?? staleWhy;
            bool stale = reject == null;
            Dropped++;
            AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} answer DROPPED: {why}{(act == StaleAction.AskAgain ? " (the host's words: asked again now)" : "")}");
            AIExperience.PlanResult("dropped", _reqReport, _reqTrigger, a?.decision ?? "", steps == null || steps.Count == 0 ? "" : steps[0].Text, a?.why, a?.say, why, secs, reply.RecallSummaryRaw, S._ansAbout);
            // refactor S2b: the kind decides; with the test switch, the sentence is compared (REJECT-MISMATCH)
            if (AITestSwitches.Test)
            {
                string mm = AIOutcomes.Mismatch("reject-stale", AIOutcomes.StaleRejectText(why), stale, $"reject='{Trim(why, 120)}'");
                if (mm != null) AIPlayerSpikeMod.Log("REJECT-MISMATCH " + mm);
            }
            if (act == StaleAction.AskAgain) { S._hostAskedAgain = true; S._chatSeen = S._reqChatSeenBefore; _pendingTrigger = _reqTrigger; _retryAt = now; return; }
            if (stale) { if (Auto && !AIBrain.Goal.IsReal && PendingFree) { _pendingTrigger = "retry"; _retryAt = now + 30f; } return; }
            if (!_askedAgain) { _askedAgain = true; _rejected = AIPlanRules.RejectedStart(why, reply.ShapeDroppedRaw); AskAgainNow(now); }   // 문구 BC L20: the refusal, then the bridge's drops
            return;
        }
        S._ansTaken = true;   // 실기 D8: this answer is applied (the plan-limit re-ask below takes it back)
        bool askedBefore = _askedAgain;   // a re-ask already went since the last answer that was taken (K1: once)
        _askedAgain = false; _rejected = null;
        { string dropped = AIPlanRules.RejectedStart(null, reply.ShapeDroppedRaw); if (dropped != null) NoteRejected(dropped); }   // 문구 BC L20: the bridge's drops, before this answer's own notes (extra / avoid / step …)
        if (AIPlanRules.IsHostTrigger(_reqTrigger)) { S._hostAskedAgain = false; S._hostTries = 0; }
        // 실행층 정비 ① 커밋 7 (design 5-6, 지킬 것 2): O (with the code's steps), whether it was giving first and N as written are
        // noted here, before the stopped plan is forgotten and before the cut
        DropView drop = AITestSwitches.CraftScript && a.decision == "set" && steps != null ? DropSnapshot(steps) : null;
        S.Plan.ForgetStopped();   // a stopped plan was shown in this answer's report
        // 무덤 도움 요청 ((라) 2026-11-16), 무덤도움판정 (2026-11-23 user decision): the say always goes out at once, whatever the
        // decision. While a grave has 3 recovery downs the fast decision model is asked beside it whether it asks the host for
        // help with that grave (AIVitals.GraveHelpSaid; its answer opens or counts the open request later). The answer's
        // "help": "grave" mark is only logged there.
        if (!string.IsNullOrEmpty(a.say))
        {
            Say(a.say);
            try { AIVitals.GraveHelpSaid(a.decision, a.say, an != null && an.HelpGrave); }   // 검수 1-2: a failure here never stops the rest of the answer
            catch (Exception e) { AIPlayerSpikeMod.LogError("GRAVE: asking whether the say is a help request failed; the answer is applied as it is", e); }
        }
        AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} APPLY trigger={_reqTrigger} decision={a.decision}{(steps != null ? $" plan=[{string.Join(" → ", steps.ConvertAll(x => x.Text))}]" : "")} order={a.order ?? "-"}{(act == StaleAction.TalkOnly ? " (stale twice: say and order only)" : staleWhy != null ? $" (stale but kept: {staleWhy})" : "")} why='{Trim(a.why, 120)}' after {secs:F1}s");
        // 재실기 N6: what a hold means is read before the answer's order changes the instruction (AIPlanRules.Hold)
        var holdMeaning = HoldMeaningNow(a.order);
        // 실게임4 K1: a set answer whose step cannot be taken is not thrown away. No step can be taken (cut 0): the say and
        // order are kept, the goal is left as it is (a follow is not taken: nothing carries it). Some can: those are set.
        bool refusedAll = act != StaleAction.TalkOnly && a.decision == "set" && cut == 0;
        string cutNote = a.decision == "set" && cut >= 0 ? AIPlanRules.RefusedNote(steps, cut, cutWhy) : null;
        if (cutNote != null) AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: report #{_reqReport} step {cut + 1}/{steps.Count} '{steps[cut].Text}' not taken: {cutWhy}{(cut > 0 ? $"; steps 1-{cut} are set" : "; the goal stays as it is")}");
        // 실행층 정비 ① P3 (검수 1 실기 전 1): an answer that replaces or stops a plan giving first — the stop is done first,
        // before the answer's instructions, as when the plan had stopped at once (SalvageCut; nothing while not giving first)
        if (act != StaleAction.TalkOnly && (a.decision == "set" && !refusedAll || a.decision == "hold" && holdMeaning == HoldMeaning.Stop)) SalvageCut(a.decision == "set" ? "새 계획을 받아 건네지 않음" : "hold 답으로 건네지 않음", true);
        // 제작쪽 실기결함 2: the host instruction the answer's base actions come from (read before the answer changes the instructions)
        HostOrder baseOrder = an?.Base != null ? AIWorldBaseRules.OrderFor(a.order, a.orders, S.Orders, S._reqOrderSeq, _baseOrdersApplied) : null;   // K1 실기 결함 2: the open base instruction the report carried when the named ones are not about a base
        List<HostOrder> followed; string completionConflict, completionConflictKey;
        S._orderAbout = S._ansAbout;   // the instruction changes this answer itself makes
        try { followed = OnOrder(server, player, now, a, act == StaleAction.TalkOnly || refusedAll, refusedAll, cutNote, out completionConflict, out completionConflictKey); }
        finally { S._orderAbout = null; }
        // valuable kinds (user decision 2026-11-08): the upper LLM's additions/removals stay until it changes them again
        string valuableChanged = AIExpedition.SetValuable(an?.Valuable);
        BagTidyStash(server, player, an, a.decision, act == StaleAction.TalkOnly, refusedAll);   // 안 쓰는 물건 정리 X2b (design 4-3): the answer's "stash"
        if (valuableChanged != "") AIPlayerSpikeMod.Log($"PLANNER: report #{_reqReport} valuable kinds {valuableChanged}");
        // secondary goals (2026-11-08 목표계층): the answer's "extra" replaces the list; omitted = unchanged
        ApplyExtra(an?.Extra);
        // avoid zones (실기 D7): the answer's "avoid" replaces the list; omitted = unchanged; no automatic expiry
        ApplyAvoid(an?.Avoid);
        // the world's bases (제작쪽 실기결함 2): the answer's "base" actions, only for a host instruction it follows or ends
        ApplyBase(server, player, an?.Base, baseOrder);
        // "step" belongs to keep / ask (a set carries its own count; hold puts the goal down)
        if (an != null && an.HasStep && a.decision != "keep" && a.decision != "ask")
            NoteRejected($"step은 keep·ask와 함께만 씀: {a.decision} 답의 step은 적용하지 않음");
        // problem report (user decision 6): the answer's "problem" field is the one path to the record; the host hears it
        // through say. Empty or the string "null": none.
        if (!string.IsNullOrWhiteSpace(a.problem))
        {
            AIPlayerSpikeMod.Log($"PROBLEM {AIAgent.Cur.Name} (report #{_reqReport}, trigger {_reqTrigger}): {Trim(a.problem, 200)} | say: {Trim(a.say, 100)}");
            AIExperience.Problem(a.problem, a.say, _reqReport, _reqTrigger);
        }
        S._lastDecision = $"{a.decision}{(steps != null ? " " + string.Join(" → ", steps.ConvertAll(x => x.Text)) : "")}{(string.IsNullOrEmpty(a.order) ? "" : $", 호스트 지시 {a.order}")} — {Trim(a.why, 120)}";
        S._lastDecisionAt = now;
        if (act == StaleAction.TalkOnly)
        {
            // asked again once already and still stale: the say and order are kept, the goal is left as it is now
            OwedSettle(a.decision, true, now);
            Applied++; S._hostAskedAgain = false;
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, "talk-only", "", a.why, a.say, staleWhy, secs, reply.RecallSummaryRaw, S._ansAbout);
            return;
        }
        if (refusedAll)
        {
            // 실게임4 K1: no step can be taken. The goal / plan goes on as it is, the why goes in the next report
            // (last_answer_rejected). Asked again at once when nothing runs or it answered the host (실기 D3), and once (AIPlanRules.RefusedAskAgain).
            OwedSettle("keep", false, now);
            Applied++;
            _rejected = AppendRejected(_rejected, completionConflict == null ? cutNote : cutNote + " " + completionConflict);   // review 작은 것 2: keep step/extra notes
            _askedAgain = true;   // until an answer is taken, no second re-ask for this
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, "set-refused", string.Join(" → ", steps.ConvertAll(x => x.Text)), a.why, a.say, cutNote, secs, reply.RecallSummaryRaw, S._ansAbout);
            ReportCompletionConflict(server, player, completionConflict, completionConflictKey);
            // 실기 D3: a refused plan for the host's request is asked again at once even under a goal (follow …), once
            bool forHost = AIPlanRules.RefusedForHost(_reqTrigger, a.order, a.orders);
            if (AIPlanRules.RefusedAskAgain(cut, AIBrain.Goal.IsReal, S.Plan.Active, S._planNext, askedBefore, forHost))
            {
                if (forHost && AIPlanRules.IsHostTrigger(_reqTrigger))
                {
                    // the host's words come back as new under their own trigger (as AskAgainNow, 검수 B2)
                    S._chatSeen = S._reqChatSeenBefore;
                    if (_pendingTrigger == null || PlanInbox.Priority(_reqTrigger) >= PlanInbox.Priority(_pendingTrigger)) _pendingTrigger = _reqTrigger;
                    _retryAt = now;
                }
                else if (PendingFree) { _pendingTrigger = "retry"; _retryAt = now; }
                AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: no step was taken{(forHost ? " for the host's request" : ", nothing runs")}: asked again now ({_pendingTrigger}){(AIBrain.Goal.IsReal ? $"; '{AIBrain.Goal.Text}' goes on meanwhile" : "")}");
            }
            else if (forHost)
                AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: no step was taken for the host's request, asked again already: the next report carries the why");
            return;
        }
        if (a.decision != "set") AIExpedition.Accepted(_reqReport, a.why);
        if (a.decision == "keep" || a.decision == "ask")
        {
            // keep: go on with the current goal / plan (or stay as you are); ask: a question in say, the goal goes on
            OwedSettle(a.decision, false, now);
            Applied++;
            // 검수 반영 3: two keeps in a row to the periodic look while the idle work runs → it stands instead of mining outside the base
            if (_reqTrigger == "periodic" && S.Idle.PeriodicAnswer(a.decision, IdleWorkParams.Default)) AIPlayerSpikeMod.Log($"IDLE {AIAgent.Cur.Name}: lowered to standing ({S.Idle.PeriodicKeeps} keeps in a row to the periodic look)");
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, a.decision, "", a.why, a.say, "", secs, reply.RecallSummaryRaw, S._ansAbout);
            if (an != null && an.HasStep) ApplyStep(server, player, now, an.StepCount, an.StepStop, S._reqGoal, true);
            BagTidyAfterAnswer(server, player, now, a.decision, false);   // 안 쓰는 물건 정리 X2 (design 2-9): the host's stop (set 2), ⑥
            return;
        }
        if (a.decision == "hold")
        {
            // 실행층 정비 ① 커밋 6 (4-0); 검수 G3: a hold that declines (Refuse) is a keep for the idle work — it goes on, so a build of
            // it on the way is still the idle work's (no decision-model call out of a fight)
            if (holdMeaning == HoldMeaning.Refuse && _reqTrigger == "periodic") S.Idle.PeriodicAnswer("hold", IdleWorkParams.Default);   // 검수 반영 3: not a keep (the count starts over)
            if (holdMeaning == HoldMeaning.Refuse) { if (S.Idle.Active) AIPlayerSpikeMod.Log($"IDLE {AIAgent.Cur.Name}: goes on (the hold of report #{_reqReport} declines a request)"); }
            else if (S.Idle.Answer("hold")) AIPlayerSpikeMod.Log($"IDLE {AIAgent.Cur.Name}: ended by the hold answer of report #{_reqReport}");
            ApplyHold(server, player, now, a, holdMeaning, S.Orders.Latest, secs, reply.RecallSummaryRaw);
            BagTidyAfterAnswer(server, player, now, "hold", holdMeaning == HoldMeaning.Stop);   // 안 쓰는 물건 정리 X2 (design 2-9): the host's stop (set 1), ⑥
            return;
        }
        // set: a goal, or a plan of steps (합의 3e). Step 1 starts now; the others start one by one without a call.
        // A step that cannot be taken (실게임4 K1): the steps before it are set, the rest and why go in the next report.
        if (cut > 0) { steps.RemoveRange(cut, steps.Count - cut); _rejected = AppendRejected(_rejected, cutNote); AddEvent($"계획을 {cut}단계까지만 받음(그 뒤 단계는 last_answer_rejected)", true); }
        string src = $"llm:{AIAgent.Cur.Id}#{_reqReport}";
        // the instructions this answer follows, and those the replaced plan was carrying, are carried by the new plan
        var carry = new List<HostOrder>(followed);
        if (S.Plan.Active) foreach (var o in S.Orders.Carried(S.Plan.Source)) if (!carry.Contains(o)) carry.Add(o);
        string limitOwner = AIExpedition.BindPlanLimits(steps, carry);
        if (limitOwner != null)
        {
            string limitNote = "명시 상한의 원래 부탁을 확정하지 못해 계획을 받지 않음: " + limitOwner;
            _rejected = AppendRejected(_rejected, limitNote);
            AddEvent(limitNote, true);
            _pendingTrigger = "retry"; _retryAt = now;
            S._ansTaken = false;   // 실기 D8: not taken, asked again: the alerts go with the re-ask
            return;
        }
        AIExpedition.Accepted(_reqReport, a.why);
        OwedSettle(a.decision, false, now);
        S.HeldWatch = false;
        var prevPre = S.Plan.BagAtSet; var prevOrders = S.Plan.BagOrders;   // 검수 2 N3: the plan before (Set forgets it)
        var k3Credit = K3SetCredit(server, player, steps);   // K3 실기 결함 1: the head steps code did after the report this answers
        if (k3Credit.Any) steps = K3SinceRule.Apply(steps, k3Credit);
        // 제련 겹침 4-1 (M2 · M4): an answer whose report carried smelt_overlap words (whatever its trigger) is checked before it is set —
        // G2: the puts this plan did already come off — so P1 · P2 and step 1's check below see the plan as it is set
        bool overlapAnswer = OverlapOn && S.OverlapAlert.InFlight != null;
        if (overlapAnswer) steps = OverlapCheckBeforeSet(server, player, steps);
        if (overlapAnswer && steps.Count == 0)
        {
            // 검수 하3: every step was a put this plan did already — the plan stays as it is (keep), not the steps as given (put again)
            AddEvent(SmeltOverlap.AllCreditedEvent, true);
            BagTidyOverlapKeep();   // 안 쓰는 물건 정리 고침 1 (하-2): the plan stays — its stash is a keep's
            Applied++;
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, "keep", "", a.why, a.say, "겹침 답: 이미 한 넣기뿐이라 계획 그대로", secs, reply.RecallSummaryRaw, S._ansAbout);
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: report #{_reqReport} overlap answer: every step was done already — kept as keep");
            return;
        }
        HostHeldRelease("set"); TidyWaitClose("새 set 답"); BagTidySetTaken(src);   // 안 쓰는 물건 정리 X2 · X2b · 고침 1 (design 2-9 · 4-3, 검수 하-2: after the overlap answer that stays a keep): only a set taken here releases the host's stop; its stash is the new plan's, ① uses the foretold defaults
        RouteFlushIdle(true);   // 상자분류정리 K5 검수 F1: the plan replaced — its store lines told go now, once (off: nothing)
        S.Plan.Set(src, steps); S.PlanTrigger = _reqTrigger;
        AIShare.TidyPlanSet(src);   // 재검수 3 사소-1: the plan set last (a T1 record of an earlier plan is not T3's; off: nothing)
        ChestMarkTaken(chestMarks);   // 상자분류정리 K3 3-6 1: the plan of the marks is taken
        S.K3.Since = null;   // K3 실기 결함 1: a new plan — nothing done for it yet
        K3GoneNow(server, player, now);   // K3 실기 결함 4: a K3 gather the set replaced is noted at once (set)
        try
        {
            // 검수 1 B1: what the give first may hand over is what the plan added; 검수 2 N3: a plan for the same host instruction
            // goes on with the count of the plan before it
            var ids = carry.ConvertAll(o => o.Id);
            var pre = AIPlanQueue.InheritPre(prevPre, prevOrders, SalvageBag(server, player, steps), ids, out bool inherited);
            S.Plan.NoteBagAtSet(pre, ids);
            if (inherited) AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: the bag count at set goes on from the plan before (same host instruction): {string.Join(", ", System.Linq.Enumerable.Select(pre, kv => $"{kv.Key} {kv.Value}"))}");
        }
        catch (Exception e) { AIPlayerSpikeMod.LogError("planner: bag at set failed", e); }
        S._shareBefore.Clear(); S._shareBeforeFirst.Clear(); S._emptyUsed.Clear(); S._emptyConsumer.Clear(); S._noRouteSaid.Clear(); S._depFirstUsed.Clear(); S._shareWalkDirty = true;
        try { AIShare.BindShown(src); } catch (Exception e) { AIPlayerSpikeMod.LogError("planner: share snapshot bind failed", e); }   // 공용생활 3-2: the plan keeps the team.base its report showed
        if (S.Idle.Answer("set")) AIPlayerSpikeMod.Log($"IDLE {AIAgent.Cur.Name}: ended by the set answer of report #{_reqReport}");   // 실행층 정비 ① 커밋 6 (4-0)
        foreach (var o in carry) o.Source = src;
        // 실행층 정비 ① 커밋 5 (5-1 · 5-2, 지킬 것 1): P1 · P2 on the plan just set, then step 1 (Plan.Current, Index 0) checked again
        var first = S.Plan.Current; string p2Event = null, p1Event = null, recheck = null;
        using (AIFrameProf.S("pa.fill")) { if (AITestSwitches.CraftScript) ReceiveFill(server, player, first, out p2Event, out p1Event); }   // 기록쓰기분리: planner.answer's parts
        bool deferFirst = AIPlanLockGate.DeferFirstStep(AIDetonate.LockedFor(AIAgent.Cur));   // 시한 잠금: step 1 is neither checked nor started now
        if (!deferFirst && AIPlanReceive.Recheck(AITestSwitches.CraftScript, firstShort != null, !ReferenceEquals(S.Plan.Current, first)))   // 검수 반영 7: the decisions are Core values
        {
            var c0 = S.Plan.Current;
            recheck = CheckGoal(server, player, c0.Do, c0.Item, c0.Count, c0.Where, c0.Keep, c0.Slot, c0.Mode, c0.Second, c0.MaxCount, c0.MaxOrder);
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: step 1 {(firstShort != null ? $"short ({Trim(firstShort, 80)}): not cut, " : "")}P1/P2 then recheck -> {(recheck != null ? "salvage" : ReferenceEquals(c0, first) ? "start" : "prep inserted")}");
        }
        // the events before the branch (지킬 것 1·3): P2 put in, P1 shortage, the dropped steps (5-6), the wait beside a station (5-7)
        if (p2Event != null) AddEvent(p2Event, true);
        if (p1Event != null) AddEvent(p1Event, true);
        if (drop != null) DropNote(drop, cut, src);   // 실행층 정비 ① 커밋 7 (5-6): after BindPlanLimits passed and the plan is set (지킬 것 3)
        if (AITestSwitches.CraftScript) SmeltWaitNote(server, player, S.Plan.Steps());   // 실행층 정비 ① 커밋 8 (5-7 2): the wait beside a station, as a fact (P2's pairs too)
        if (overlapAnswer) OverlapNotesAfterSet();   // 제련 겹침 G3 · G4: an overlap answer set — words only
        if (AITestSwitches.CraftScript) OverlapOwnPlan(server, player, overlapAnswer);   // 제련 겹침 3-1 ①: my row on the board and my takes' waits (smeltoverlap.on); queued, never sent here (M5)
        if (deferFirst)
        {
            // 시한 잠금: taken — step 1 starts on a later tick once the lock is gone (never the fail branch P3 now)
            S._startCurrent = true;
            Applied++;
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, a.decision, string.Join(" → ", steps.ConvertAll(x => x.Text)), a.why, a.say, "받음, 1단계는 다음 틱에 시작(시한 잠금)", secs, reply.RecallSummaryRaw, S._ansAbout);
            AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: report #{_reqReport} set taken under the detonate lock: step 1 '{S.Plan.Current?.Text}' starts on a later tick");
            AIPlayerSpikeMod.Reply($"AI 계획(위쪽 LLM) 받음, 1단계는 다음 틱에 시작(시한 잠금)", ChatKind.Status);
            return;
        }
        if (ChestFirstSkip(server, player, now))
        {
            // 상자분류정리 K3 3-6 (재검수 새5): step 1 passed over by the chest check — taken; the goal that ran ended; StartCurrentStep passes it next tick
            Applied++;
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, a.decision, string.Join(" → ", steps.ConvertAll(x => x.Text)), a.why, a.say, "받음, 1단계는 상자 검사로 건너뜀", secs, reply.RecallSummaryRaw, S._ansAbout);
            AIPlayerSpikeMod.Reply("AI 계획(위쪽 LLM) 받음, 1단계는 상자 검사로 건너뜀", ChatKind.Status);
            return;
        }
        if (AIPlanReceive.After(recheck) == AIPlanReceive.Branch.Salvage)
        {
            // 지킬 것 4~6: whatever the error, taken and on to the give-first (P3); the goal that ran ends first; the report queued
            ReceiveFailed(server, player, now, recheck);
            Applied++;
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, a.decision, string.Join(" → ", steps.ConvertAll(x => x.Text)), a.why, a.say, "받음, 1단계 시작 못 함: " + recheck, secs, reply.RecallSummaryRaw, S._ansAbout);
            AIPlayerSpikeMod.Reply($"AI 계획(위쪽 LLM) 받음, 1단계 시작 못 함: {Trim(recheck, 80)}", ChatKind.Status);
            return;
        }
        // 공용생활 큐 (R3 2a, 검수 G6): at the base the owed deposit goes first — only after step 1 was checked (its own recheck and P3
        // branch are the plan's), only steps that can start now, never in a plan answering the host's own words
        ShareSetFront(server, player);
        DeferReturnFront(server, player);   // 상자분류정리 D-S1 규칙 6: a new plan while carrying outside every base with the bag full — the role chest steps first (off: nothing)
        if (StoreRouteFirst(server, player, now))
        {
            // 상자분류정리 K5 4-3-2: step 1 a store with nothing to put / no chest — taken; the goal that ran ended; StartCurrentStep acts on it next tick
            Applied++;
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, a.decision, string.Join(" → ", steps.ConvertAll(x => x.Text)), a.why, a.say, "받음, 1단계 보관은 다음 틱에 용도 상자로 정함", secs, reply.RecallSummaryRaw, S._ansAbout);
            AIPlayerSpikeMod.Reply("AI 계획(위쪽 LLM) 받음, 1단계 보관은 다음 틱에 용도 상자로 정함", ChatKind.Status);
            return;
        }
        if (OwedStoreFirst(server, player, now))
        {
            // K5b N3 (상자분류정리 K5 StoreRouteFirst's place): step 1 a store with no where holding another's share, no base chest reachable —
            // taken; the goal that ran ended; StartCurrentStep ends it as held next tick (a base chest found: its where set, SetGoalFrom below)
            Applied++;
            AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, a.decision, string.Join(" → ", steps.ConvertAll(x => x.Text)), a.why, a.say, _owedFirstSplit ? "받음, 1단계 보관은 품목별로 나눠 다음 틱에 용도 상자로 정함" : "받음, 1단계 보관은 남의 몫이라 기지 상자에 닿을 때까지 들고 있음", secs, reply.RecallSummaryRaw, S._ansAbout);
            AIPlayerSpikeMod.Reply(_owedFirstSplit ? "AI 계획(위쪽 LLM) 받음, 1단계 보관은 품목별로 나눠 다음 틱에 용도 상자로 정함" : "AI 계획(위쪽 LLM) 받음, 1단계 보관은 남의 몫이라 기지 상자에 닿을 때까지 들고 있음", ChatKind.Status);   // review-bs Q3
            return;
        }
        using (AIFrameProf.S("pa.goal"))   // answer-stall.md: the end of the goal that ran and the new goal's start (their records) were here
        {
            if (ReferenceEquals(S.Plan.Current, steps[0]))
            { SetGoalFrom(server, player, steps[0].Do, steps[0].Item, steps[0].Count, src, steps[0].Where, steps[0].Keep, steps[0].Slot, steps[0].Mode, steps[0].Second, steps[0].MaxCount, steps[0].MaxOrder, steps[0].CountIs); ApplyStepExtras(steps[0]); }   // 채집 손 규칙 K1
            else { var s0 = S.Plan.Current; SetGoalFrom(server, player, s0.Do, s0.Item, s0.Count, src, s0.Where, s0.Keep, s0.Slot, s0.Mode, s0.Second, s0.MaxCount, s0.MaxOrder, s0.CountIs); ApplyStepExtras(s0); }   // 커밋 5: P2 put a step first (its CountIs: null = the default)
        }
        Applied++;
        using (AIFrameProf.S("pa.result")) AIExperience.PlanResult("accepted", _reqReport, _reqTrigger, a.decision, string.Join(" → ", steps.ConvertAll(x => x.Text)), a.why, a.say, cutNote ?? "", secs, reply.RecallSummaryRaw, S._ansAbout);
        AIPlayerSpikeMod.Reply($"AI 목표(위쪽 LLM): {AIBrain.Goal.Text}{(steps.Count > 1 ? $" (계획 1/{steps.Count})" : "")}", ChatKind.Status);
    }

    // The owed plan call (M1) after an applied answer: set / hold replace it; keep / ask / talk-only send it once now
    // when nothing runs (AIPlanRules.OwedCallGoes).
    private static void OwedSettle(string decision, bool talkOnly, float now)
    {
        if (S._ansOwed == null) return;
        S._ansOwedHandled = true;
        bool goes = AIPlanRules.OwedCallGoes(decision, talkOnly, AIBrain.Goal.IsReal || S._planNext, S.Plan.Active);
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: owed {S._ansOwed} after report #{_reqReport} ({(talkOnly ? "talk-only" : decision)}): {(goes ? "sent now" : "not needed")}");
        if (!goes) return;
        if (PendingFree) { _pendingTrigger = S._ansOwed; _retryAt = now; }
        else OwedRides(S._ansOwed);
    }

    // The owed plan call when the answer was not applied (dropped, failed, asked again): it goes as the next report, or
    // rides on the one already waiting (that answer settles it).
    private static void OwedAfter(float now)
    {
        if (S._ansOwed == null || S._ansOwedHandled) return;
        if (PendingFree) { _pendingTrigger = S._ansOwed; if (_retryAt < now) _retryAt = now; AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: owed {S._ansOwed} goes next (report #{_reqReport} not applied)"); }
        else if (_pendingTrigger != S._ansOwed) OwedRides(S._ansOwed);
    }

    // The owed call meets a report already waiting (재검수 작은 지적 2): that report is built when it is sent, after the plan
    // ended, so it already shows the end; it goes under the more urgent of the two triggers and nothing stays owed.
    private static void OwedRides(string owed)
    {
        string w = _pendingTrigger;
        if (PlanInbox.Priority(owed) > PlanInbox.Priority(w)) _pendingTrigger = owed;
        AIPlayerSpikeMod.Log($"PLAN {AIAgent.Cur.Name}: owed {owed} goes with the waiting report ({w} -> {_pendingTrigger})");
    }

    // A re-ask after a rejected answer goes now. The host's words keep their trigger and come back as new (검수 B2);
    // other reports go as "retry".
    private static void AskAgainNow(float now)
    {
        if (AIPlanRules.IsHostTrigger(_reqTrigger)) { S._chatSeen = S._reqChatSeenBefore; _pendingTrigger = _reqTrigger; }
        else _pendingTrigger = "retry";
        _retryAt = now;
    }

    // 채집 손 규칙 K1 (handrule-design 제작 쪽 K1, H5): a plan step's K3 extras (max_s, by, 위에서정함) onto the goal it just set —
    // after each SetGoalFrom of a plan step (StartNextStep, ApplyAnswer's two, AIPlanner.Materials); a step without them: the defaults
    internal static void ApplyStepExtras(PlanStep st)
    {
        var g = AIGoals.Goal; if (st == null || g == null) return;
        g.maxSeconds = st.MaxSeconds; g.by = st.By ?? ""; g.fromAbove = st.FromAbove; g.endWhy = "";
    }

    private static void SetGoalFrom(World server, Entity player, string d, string item, int count, string source, string where = null, int keep = -1, int slot = -1, string mode = null, string second = null, int maxCount = -1, int maxOrder = -1, string countIs = null)
    {
        if (!AIGoalKinds.TryWire(d, out GoalKind kind)) kind = GoalKind.Follow;
        ObjectID id = ObjectID.None; string nm = "";
        if (kind == GoalKind.Gather || kind == GoalKind.Craft || kind == GoalKind.Place || kind == GoalKind.Farm || kind == GoalKind.Cook || kind == GoalKind.Maintenance || kind == GoalKind.Smelt || AIGoalKinds.IsInventory(kind) || (kind == GoalKind.Store && !string.IsNullOrEmpty(item) && item != "null")) AIBrain.TryItemPublic(item ?? "", out id, out nm);
        count = AILifeGoalForm.CountFor(d, AIInventoryGoalForm.CountFor(kind, count));
        AIGoals.SetGoal(server, player, kind, id, nm, kind == GoalKind.Place && count < 1 ? 1 : count, source, where, keep, slot, mode, second, maxCount, maxOrder, countIs);   // 목표 수 규칙: the step's count_is
    }

    // What the answer does with the host's instructions (합의 2; AIHostOrders.ApplyAnswer): "order" for the latest, if the
    // answer's report carried it (검수 F1), "orders" for earlier open ones (재검수 R3). Fields only (재검수 R2): no order, no
    // change. Returns the instructions this answer follows (a set answer's source carries them).
    private static List<HostOrder> OnOrder(World server, Entity player, float now, PlanAnswerJ a, bool talkOnly,
        bool refusedAll, string cutNote, out string completionConflict, out string completionConflictKey)
    {
        completionConflict = completionConflictKey = null;
        string order = a.order;
        IDictionary<int, string> orders = a.orders;
        if (refusedAll && S.Plan.Active && !S.Plan.Salvaging && AIGoals.Goal.IsReal && AIGoals.Goal.source == S.Plan.Source)   // 실행층 정비 ① P3 (검수 1): a plan giving first has no steps to come
        {
            string pending = "";
            bool unfinished = S.Plan.HasNext;
            if (unfinished) pending = $"현재 계획에 아직 {S.Plan.Rest().Count}개 후속 단계가 남아 있음";
            else unfinished = AIGoals.CompletionPending(server, player, now, out pending);
            if (unfinished)
            {
                var blocked = new List<int>();
                foreach (var carried in S.Orders.Carried(S.Plan.Source))
                {
                    if (carried == S.Orders.Latest)
                    {
                        if (AIPlanRules.OrderApplies(S._reqOrderSeq, carried.Id) && AIPlanRules.OrderState(order) == "끝남")
                        { order = null; blocked.Add(carried.Id); }
                    }
                    else if (AIPlanRules.EarlierOrderApplies(carried.Id, S._reqOrderSeq) && orders != null &&
                        orders.TryGetValue(carried.Id, out string state) && AIPlanRules.OrderState(state) == "끝남")
                    {
                        if (ReferenceEquals(orders, a.orders)) orders = new Dictionary<int, string>(a.orders);
                        orders.Remove(carried.Id);
                        blocked.Add(carried.Id);
                    }
                }
                if (blocked.Count > 0)
                {
                    completionConflictKey = $"{S.Plan.Source}|{AIGoals.GoalRevision}|{string.Join(",", blocked)}|{pending}";
                    completionConflict = $"원래 부탁 #{string.Join(",#", blocked)} 완료 선언을 보류함. 운반 계획 {S.Plan.Source}, 목표 세대 {AIGoals.GoalRevision}. {pending}. 새 계획은 실행되지 않았음 ({cutNote}). 현재 관측으로 부탁의 완료·계속·미룸·포기를 다시 판단해야 함.";
                    AIPlayerSpikeMod.Log("ORDER completion unconfirmed: " + completionConflict);
                }
            }
        }
        return S.Orders.ApplyAnswer(order, orders, _reqTrigger, S._reqOrderSeq, talkOnly,
            Trim(string.IsNullOrEmpty(a.say) ? a.why : a.say, 120), a.why, OnOrderChanged,
            m => AIPlayerSpikeMod.Log($"ORDER {AIAgent.Cur.Name} (report #{_reqReport}): {m}"));
    }

    private static void ReportCompletionConflict(World server, Entity player, string conflict, string key)
    {
        if (conflict == null) return;
        string scope = $"{S.Plan.Source}|{AIGoals.GoalRevision}";
        if (S.CompletionConflictScope != scope)
        {
            S.CompletionConflictScope = scope;
            S.ReportedCompletionConflicts.Clear();
        }
        if (!S.ReportedCompletionConflicts.Add(key)) return;
        RequestReplan(server, player, conflict);
    }

    // null when the answer can be applied. staleWhy (not a rejection by itself): the answer came too late or for another
    // state; AIPlanRules.OnStale decides what that means for this trigger. cut / cutWhy (실게임4 K1, not a rejection
    // either): the first step of a set answer that cannot be taken now and why, -1 when all can; the steps before it are
    // set, the say and order are applied anyway (AIPlanRules.PlanCut).
    private static string CheckReason(World server, Entity player, PlanAnswerJ a, List<PlanStep> steps, float secs, out string staleWhy, out int cut, out string cutWhy, out string firstShort)
    {
        staleWhy = null; cut = -1; cutWhy = null; firstShort = null;
        if (a == null || string.IsNullOrEmpty(a.decision)) return "답 JSON이 없음";
        if (a.@for == null || a.@for.report != _reqReport || a.@for.goal_rev != _reqRev) return $"답의 for가 보낸 보고와 다름(report {a.@for?.report}/{_reqReport}, goal_rev {a.@for?.goal_rev}/{_reqRev})";
        // the goal revision moves with every plan step too; steps of the same plan going on, or that plan ending well while
        // nothing else came, are not a new state (실게임2 N1, 실게임3 M1)
        if (AIPlanRules.RevStale(_reqRev, AIBrain.GoalRevision, S._reqPlanSource, AIPlanRules.PlanNow(S.Plan.Active, AIPlanRules.PlanKey(S.Plan.Active, S.Plan.Salvaging, S.Plan.Source), S._ansEnded, AIBrain.Goal.IsReal))) staleWhy = $"오래된 답: 목표 수정 번호가 바뀜({_reqRev}→{AIBrain.GoalRevision})";
        else if (AIVitals.Downs != _reqDowns) staleWhy = "오래된 답: 기다리는 동안 쓰러짐";
        // A slow answer still applies when the goal, down state and current conditions agree.
        if (a.decision == "hold" || a.decision == "ask" || a.decision == "keep") return null;
        if (a.decision != "set") return $"모르는 decision '{a.decision}'";
        if (steps == null || steps.Count == 0) return "set에 goal이나 plan이 없음";
        // step 1 starts now: checked against the world now; later steps only for their form (the world will differ)
        int max = steps.Count;
        AIStepShort.Clear();
        // 상자분류정리 K3 3-6: a step 1 the chest check passes over is not checked against the world (it never starts; ChestFirstSkip)
        var errs = new List<string> { AIChestSortPlan.FirstPassed(steps, AITestSwitches.ChestSortActive) ? null : CheckGoal(server, player, steps[0].Do, steps[0].Item, steps[0].Count, steps[0].Where, steps[0].Keep, steps[0].Slot, steps[0].Mode, steps[0].Second, steps[0].MaxCount, steps[0].MaxOrder) };
        // 실행층 정비 ① 커밋 5 (5-1 R1, 지킬 것 1·7): a first step that is only short is not cut — P1 · P2 then a second check (Apply)
        if (errs[0] != null && AITestSwitches.CraftScript && AIStepShort.Marked) { firstShort = errs[0]; errs[0] = null; }
        for (int i = 1; i < steps.Count && i < max; i++) errs.Add(StepForm(steps[i]) ?? CraftRefused(server, steps[i]));
        cut = AIPlanRules.PlanCut(errs);
        if (cut >= 0) cutWhy = errs[cut];
        return null;
    }

    // 사용자 플레이 3 F (2부 882.6 ChatGPT craft WaterCan, blocked at every workbench "대체 재료 또는 출력 규칙 미확인"): a craft step
    // whose recipe the executor cannot make at any station is a step that cannot be taken — cut there like any other, said in
    // last_answer_rejected, so the upper LLM mends the plan in its next answer. Only with craftscript on (off: as before).
    private static string CraftRefused(World server, PlanStep s)
    {
        if (!AITestSwitches.CraftScript || s == null || s.Do != AIGoalKinds.Of(GoalKind.Craft).WireName || !AIBrain.TryItemPublic(s.Item ?? "", out ObjectID cid, out _)) return null;
        if (AIChestSortPlan.OutOfWalk(s, AITestSwitches.ChestSortActive)) return null;   // 상자분류정리 K3: a chest craft passed over is not refused for its recipe (it never runs)
        string why = AICraft.ExecutorRefuses(server, cid);
        return why == null ? null : $"craft {s.Item}: {why}";
    }

    // A later plan step: a known kind, a known item where one is needed, a count in range.
    private static string StepForm(PlanStep s)
    {
        string d = s.Do;
        string limitForm = AIGatheringRules.LimitForm(d, s.Count, s.MaxCount, s.MaxOrder);
        if (limitForm != null) return limitForm;
        string lifeForm = AILifeGoalForm.Check(s);
        if (lifeForm != null) return lifeForm;
        if (d == "maintain")
            return AILifeGoalForm.Text(s.Item) == null || AIBrain.TryItemPublic(s.Item, out _, out _) ? null : $"모르는 품목 '{s.Item}'";
        if (d == AIGoalKinds.Of(GoalKind.Smelt).WireName)   // 2026-11-08 자동 가공 (form checked in AILifeGoalForm.Check)
            return AILifeGoalForm.Text(s.Item) == null || AIBrain.TryItemPublic(s.Item, out _, out _) ? null : $"모르는 품목 '{s.Item}'";
        if (d == "farm" || d == "cook")
        {
            if (AILifeGoalForm.Text(s.Item) != null && !AIBrain.TryItemPublic(s.Item, out _, out _)) return $"모르는 품목 '{s.Item}'";
            if (AILifeGoalForm.Text(s.Second) != null && !AIBrain.TryItemPublic(s.Second, out _, out _)) return $"모르는 품목 '{s.Second}'";
            return null;
        }
        if (AIGoalKinds.TryWire(d, out var ik) && (AIGoalKinds.IsInventory(ik) || ik == GoalKind.Store))
        {
            string form = AIInventoryGoalForm.Check(s);
            if (form != null) return form;
            return string.IsNullOrEmpty(s.Item) || s.Item == "null" || s.Item == "none" || AIBrain.TryItemPublic(s.Item, out _, out _) ? null : $"모르는 품목 '{s.Item}'";
        }
        if (d == AIGoalKinds.Of(GoalKind.Gather).WireName || d == AIGoalKinds.Of(GoalKind.Craft).WireName)
        {
            if (!AIBrain.TryItemPublic(s.Item ?? "", out _, out _)) return $"모르는 품목 '{s.Item}'";
            int hi = AIGoalKinds.Of(d == AIGoalKinds.Of(GoalKind.Gather).WireName ? GoalKind.Gather : GoalKind.Craft).PlannerMaxCount;
            if (s.Count < 1 || s.Count > hi) return $"개수 범위 밖({s.Count})";
            return null;
        }
        if (d == AIGoalKinds.Of(GoalKind.Store).WireName) return string.IsNullOrEmpty(s.Item) || s.Item == "null" || AIBrain.TryItemPublic(s.Item, out _, out _) ? null : $"모르는 품목 '{s.Item}'";
        if (d == AIGoalKinds.Of(GoalKind.Home).WireName || d == AIGoalKinds.Of(GoalKind.Farm).WireName || d == AIGoalKinds.Of(GoalKind.Cook).WireName || d == AIGoalKinds.Of(GoalKind.Explore).WireName || d == AIGoalKinds.Of(GoalKind.Follow).WireName) return null;
        // 제작대-놓기 §2.3: the where's form; place also a known item and a count in range
        if (d == AIGoalKinds.Of(GoalKind.Goto).WireName) return AIPlaces.WhereForm(d, s.Where);
        // 실기 D9: recover_grave takes a where (the grave tile) only; left out = the latest grave of lost_on_down
        if (d == AIGoalKinds.Of(GoalKind.Grave).WireName)
            return AILifeGoalForm.Text(s.Item) != null || s.Count >= 0 || s.Keep >= 0 || s.Slot >= 0 ? "recover_grave는 where만 받음(item·count·keep·slot 없음)" : AIGraveRules.WhereForm(s.Where);
        if (d == AIGoalKinds.Of(GoalKind.Place).WireName)
        {
            if (!AIBrain.TryItemPublic(s.Item ?? "", out _, out _)) return $"모르는 품목 '{s.Item}'";
            if (s.Count > AIGoalKinds.Of(GoalKind.Place).PlannerMaxCount) return $"개수 범위 밖({s.Count})";
            return AIPlaces.WhereForm(d, s.Where);
        }
        return $"모르는 goal.do '{d}'";
    }

    // One goal against the world now (an answer's goal, or a plan step when it starts).
    private static string CheckGoal(World server, Entity player, string d, string item, int count, string where = null, int keep = -1, int slot = -1, string mode = null, string second = null, int maxCount = -1, int maxOrder = -1)
    {
        string limitForm = AIGatheringRules.LimitForm(d, count, maxCount, maxOrder);
        if (limitForm != null) return limitForm;
        string lifeForm = AILifeGoalForm.Check(new PlanStep(d, item, count, where, keep, slot, mode, second));
        if (lifeForm != null) return lifeForm;
        if (d == "maintain")
        {
            string form = StepForm(new PlanStep(d, item, count, where, keep, slot, mode, second));
            if (form != null) return form;
            ObjectID maintenanceItem = ObjectID.None;
            if (AILifeGoalForm.Text(item) != null) AIBrain.TryItemPublic(item, out maintenanceItem, out _);
            return AIMaintenance.CheckGoal(server, player, maintenanceItem, slot, mode, where);
        }
        if (d == AIGoalKinds.Of(GoalKind.Smelt).WireName)
        {
            string form = StepForm(new PlanStep(d, item, count, where, keep, slot, mode, second));
            if (form != null) return form;
            ObjectID smeltItem = ObjectID.None;
            if (AILifeGoalForm.Text(item) != null) AIBrain.TryItemPublic(item, out smeltItem, out _);
            return AISmelt.CheckGoal(server, player, AILifeGoalForm.Text(mode), smeltItem, count, where);
        }
        if (d == "farm" || d == "cook")
        {
            string form = StepForm(new PlanStep(d, item, count, where, keep, slot, mode, second));
            if (form != null) return form;
            // Explicit selectors are narrowed in the tree; physical validity is checked at execution.
            if (AILifeGoalForm.Text(mode) != null || AILifeGoalForm.Text(item) != null || AILifeGoalForm.Text(second) != null || AILifeGoalForm.Text(where) != null) return null;
        }
        if (AIGoalKinds.TryWire(d, out var ik) && (AIGoalKinds.IsInventory(ik) || ik == GoalKind.Store && (!string.IsNullOrEmpty(item) && item != "null" || keep >= 0 || slot >= 0 || count > 0 || !string.IsNullOrEmpty(where))))
        {
            string form = StepForm(new PlanStep(d, item, count, where, keep, slot));
            if (form != null) return form;
            ObjectID iid = ObjectID.None;
            if (!string.IsNullOrEmpty(item) && item != "null" && item != "none") AIBrain.TryItemPublic(item, out iid, out _);
            return AIInventory.CheckGoal(server, player, ik, iid, AIInventoryGoalForm.CountFor(ik, count), where, keep, slot);
        }
        if (d == AIGoalKinds.Of(GoalKind.Gather).WireName)
        {
            if (!AIBrain.TryItemPublic(item ?? "", out ObjectID id, out _)) return $"모르는 품목 '{item}'";
            if (!AIKnowledge.KnownItems(server, player).Contains(id)) return $"아직 알게 되지 않은 품목 '{item}'";
            if (count < 1 || count > AIGoalKinds.Of(GoalKind.Gather).PlannerMaxCount) return $"개수 범위 밖({count})";
            return null;
        }
        if (d == AIGoalKinds.Of(GoalKind.Craft).WireName)
        {
            if (!AIBrain.TryItemPublic(item ?? "", out ObjectID cid, out _)) return $"모르는 품목 '{item}'";
            if (AICook.IsCookedFood(server, cid, 0)) return $"요리한 음식 '{item}'은 craft가 아니라 cook 목표로 만든다";
            // 2026-11-08 자동 가공: a result only a ProcessResources station makes (CopperBar), or a craft aimed at such a
            // station, is refused with the smelt form to use instead
            string craftAt = AILifeGoalForm.Text(where);
            bool autoWhere = craftAt != null && craftAt.StartsWith("station:", StringComparison.Ordinal) && Enum.TryParse(craftAt.Substring(8, Math.Max(0, craftAt.IndexOf('@') - 8)), out ObjectID whereId) && AISmelt.IsProcessStation(server, whereId);
            if (AISmelt.IsSmeltOnly(server, player, cid) || autoWhere)
            {
                string skey = autoWhere ? craftAt : null;
                if (skey == null && AISmelt.Resolve(server, player, "put", cid, null, out string resolved) == null) skey = resolved;
                var kinds = AISmelt.StationKindsFor(server, cid);
                string why = AISmeltRules.CraftRejected(item, kinds.Count > 0 ? string.Join("/", kinds) : "", skey);
                AIPlayerSpikeMod.Log($"PLAN: craft {item}{(craftAt != null ? " at " + craftAt : "")} refused — auto processing: {why}");
                return why;
            }
            if (!AICraft.KnownRecipe(server, player, cid, out _)) return AICraft.CraftFact(server, player, cid);   // 제작대-놓기 §2.5: the way to it, not only "unknown"
            string heldOut = AIBasePlanPlace.CraftHeld(server, player, cid);   // 기지 설계 3판 검수 중요 2 (A안): its station deferred outside the main base — held till the member is back in it
            if (heldOut != null) return heldOut;
            string refused = CraftRefused(server, new PlanStep(d, item, count, where));   // 사용자 플레이 3 F: a recipe the executor cannot make
            if (refused != null) return refused;
            if (count < 1 || count > AIGoalKinds.Of(GoalKind.Craft).PlannerMaxCount) return $"개수 범위 밖({count})";
            return null;
        }
        if (d == AIGoalKinds.Of(GoalKind.Store).WireName)
        {
            ObjectID sid = ObjectID.None;
            if (!string.IsNullOrEmpty(item) && item != "null" && !AIBrain.TryItemPublic(item, out sid, out _)) return $"모르는 품목 '{item}'";
            if (AIBase.Storable(server, player, sid).Count == 0) return $"가방에 넣을 것이 없음(bag_storable 참고){(sid != ObjectID.None ? $": {sid}" : "")}";
            return null;
        }
        if (d == AIGoalKinds.Of(GoalKind.Home).WireName) return AIBase.BaseDist(AIBody.Pos(server, player)) > AIBase.HomeArrive ? null : "이미 기지에 있음";
        if (d == AIGoalKinds.Of(GoalKind.Farm).WireName) return AIFarm.CanFarm(server, player);
        if (d == AIGoalKinds.Of(GoalKind.Cook).WireName) return AICook.CanCook(server, player);
        if (d == AIGoalKinds.Of(GoalKind.Explore).WireName) return null;
        if (d == AIGoalKinds.Of(GoalKind.Follow).WireName) return math.lengthsq(AIBody.HostPosition(server, player)) >= 0f ? null : "호스트가 없음";
        if (d == AIGoalKinds.Of(GoalKind.Goto).WireName) return AIPlaceGoal.CheckGoto(server, player, where);   // 제작대-놓기 §2.3
        if (d == AIGoalKinds.Of(GoalKind.Place).WireName) return AIPlaceGoal.CheckPlace(server, player, item, count, where);
        if (d == AIGoalKinds.Of(GoalKind.Grave).WireName)   // 실기 D9: the form, then whether that grave is known / still there / mine
            return StepForm(new PlanStep(d, item, count, where, keep, slot)) ?? AIGrave.CheckGoal(server, player, where);
        return $"모르는 goal.do '{d}'";
    }

    // TEST ONLY: one GET /v1/health from inside the game (does the game allow plain http to localhost?).
    public static void HealthProbe()
    {
        _health = UnityWebRequest.Get(BridgeUrl + "/v1/health");
        _health.timeout = 10;
        _health.SendWebRequest();
        AIPlayerSpikeMod.Log($"PLANNER: health probe sent to {BridgeUrl}/v1/health");
    }

    // cut at n characters without splitting a surrogate pair (an emoji, 검수 작은 지적 8)
    private static string Trim(string s, int n)
    {
        if (string.IsNullOrEmpty(s) || s.Length <= n) return s;
        if (n > 0 && char.IsHighSurrogate(s[n - 1])) n--;
        return s.Substring(0, n) + "…";
    }
}
