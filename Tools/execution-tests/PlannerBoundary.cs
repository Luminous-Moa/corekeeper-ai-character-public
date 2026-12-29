using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Networking;

// Stage 8a H9: real Delivery, Events, StepResult, ReplanAfterAnswer are compiled whole, and real Answer, Apply,
// CheckReason, StepForm, Disable, Reset, TurnOn, AlertsSettled, PauseSettle, OnBackUp, OnHostSaid, OnHostGoal, Say,
// OnOrder, ApplyHold, BagTidyAskAnswer · BagTidyAskTaken · BagTidyAnswerEnd and LockRecheck are extracted from production in run.ps1;
// AIPlanner.BagLock.cs is compiled whole.
// Same-name stubs (Answer, Disable, AlertsSettled, OwedSettle, OwedAfter, BagTidyAnswerEnd, NoteChestHostEvent,
// OnOrderChanged, SetOrder, fake Chat, fake _events) are removed; only unrelated feature hooks and HTTP transport live here.
public static partial class AIPlanner
{
    private static State S => Cur;
    public static AIChatLog Chat = new AIChatLog();
    private const string BridgeUrl = "offline://planner";

    private static bool Watching => AIPlanRules.Watching(Auto, AIBrain.Goal.IsReal, S._planNext || S.Plan.Paused != null, S.HeldWatch, S.Idle.Active, S.Plan.IsHeld);
    public static bool Auto { get => S.Auto; set => S.Auto = value; }
    private static int _reqReport { get => S._reqReport; set => S._reqReport = value; }
    private static string _reqTrigger { get => S._reqTrigger; set => S._reqTrigger = value; }
    private static int _reportId { get => S._reportId; set => S._reportId = value; }
    private static int _tries { get => S._tries; set => S._tries = value; }
    private static bool _askedAgain { get => S._askedAgain; set => S._askedAgain = value; }
    private static float _retryAt { get => S._retryAt; set => S._retryAt = value; }
    private static string _pendingTrigger { get => S.Inbox.HasPending ? S.Inbox.Pending.Kind : null; set { if (value == null) { S.Inbox.Clear(); S._pendingIsReask = false; S._pendingIsBackoff = false; } else PendingPut(value); } }
    private static float _lastGoalMinutes { get => S._lastGoalMinutes; set => S._lastGoalMinutes = value; }
    private static float _holdUntil { get => S._holdUntil; set => S._holdUntil = value; }
    public static int Calls { get => S.Calls; set => S.Calls = value; }
    public static int Applied { get => S.Applied; set => S.Applied = value; }
    public static int Dropped { get => S.Dropped; set => S.Dropped = value; }
    public static int Failed { get => S.Failed; set => S.Failed = value; }
    private static List<float> _lat => S._lat;

    public static long? TestUnixNow;
    private static long UnixNow => TestUnixNow ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    internal static long UnixNowForTest => UnixNow;
    private static double UnixNowF => (double)UnixNow;

    private static string Esc(string text) => AIPlanReport.EscOf(text);
    public static StepResult LastEndForTest => LastEnd;

    // Test hooks & counters
    public static int DisposedRequests;
    public static string LastRequestBody;
    public static Action<int> BeforeBuildReportHook;
    public static Action<int> AfterBuildReportHook;
    public static Func<string, string, int, string> TestCheckGoalHook;
    public static Action<string> TestStationIntentHook;
    public static Action<List<PlanStep>> TestDropSnapshotHook;
    public static Action<int, bool> OnUnusedAnswerEnd;
    public static Func<List<BaseInput>, HostOrder, bool> TestApplyBaseHook;
    public static Action<World, Entity> TestShareSetFrontHook;
    public static Action<World, Entity, float> TestStartCurrentStepHook;
    public static int PlanPrefAppliedCountForTest => _planPrefOrdersApplied.Count;
    public static bool BagTidyTestHasGear;
    public static bool BagTidyTestStanding;

    // Gather helpers invoked by AIPlanReport.BuildReport boundary (mirrors AIReportGather.Run)
    internal static ReportFailuresFacts TakeAlertsForReportForTest(int reportId)
    {
        S.GearAlert.Take();
        S.SmeltAlert.Take(e => e.Clone(), e => e.DedupKey);
        S.FindAlert.Take();
        S.OverlapAlert.Take(UnixNowF);
        S.PlanDrop.Mark(reportId, S.PlanDrop.OwnerLive(S.Plan));
        return TakeRecentFailuresFacts(UnixNow, Time.realtimeSinceStartup);
    }

    internal static bool BagTidyGatherForTest(string trigger, int reportId)
    {
        if (!AITestSwitches.ChestSortActive) return false;
        var led = S.BagTidy;
        string kind = led.TakeAsk(trigger, BagTidyTestStanding || S.Idle.Active || (S.HeldWatch && !S.Plan.Active && !AIGoals.Goal.IsReal));
        if (kind == null || !BagTidyTestHasGear) return false;
        led.Asked(reportId, trigger);
        return true;
    }

    // Test-accessible wrappers over real planner lifecycle methods
    public static bool Pending => _pendingTrigger != null;
    public static void SetReplanPendingForTest(bool pending) => _pendingTrigger = pending ? "action_replan" : null;
    public static void SetPendingTriggerForTest(string trigger) => _pendingTrigger = trigger;
    public static string RejectedForTest
        => !string.IsNullOrEmpty(S._fullRejected?.Reason) ? S._fullRejected.Reason
         : (S.LastDecision?.PartialRejects != null && S.LastDecision.PartialRejects.Count > 0
            ? string.Join(" / ", S.LastDecision.PartialRejects)
            : null);
    public static string PendingTriggerForTest => _pendingTrigger;
    public static float RetryAtForTest { get => _retryAt; set => _retryAt = value; }
    public static bool HasInFlightForTest => S.Delivery != null;
    public static int TriesForTest { get => _tries; set => _tries = value; }
    public static int ShareBeforeCallsForTest;
    public static int DeferReturnBeforeCallsForTest;
    public static bool PendingIsReaskForTest { get => S._pendingIsReask; set => S._pendingIsReask = value; }
    public static bool PendingIsBackoffForTest { get => S._pendingIsBackoff; set => S._pendingIsBackoff = value; }
    public static bool AskedAgainForTest { get => _askedAgain; set => _askedAgain = value; }
    public static void ReportForTest(World w, Entity p, string trigger) => Report(w, p, trigger);
    public static void SendHeldForTest(float? nowOverride = null, bool sendLate = false, float held = 0f)
        => SendHeldRequest(nowOverride ?? Time.realtimeSinceStartup, sendLate, held);
    public static void FinishAnswerForTest(World w, Entity p, float now) => FinishAnswer(w, p, now);
    public static void EndByStopForTest(World w, Entity p, float now, AIGoal g, int report) => EndByStop(w, p, now, g, report);
    public static bool CodeHandlesForTest(World w, Entity p, StepResult r, string trigger, float now) => CodeHandles(w, p, r, trigger, now);
    public static void RoutePassForTest(World w, Entity p, PlanStep st, string why) => RoutePass(w, p, st, why);
    public static void OwedStoreHeldEndForTest(World w, Entity p, PlanStep st) => OwedStoreHeldEnd(w, p, st, new OwedStoreHeldFact(OwedStoreHeldKind.SingleNoChest, st?.Item ?? "", 1, 0));
    public static void AddResultEventForTest(StepResult r) => AddResultEvent(r);
    internal static void TickJoinForTest(float now)
    {
        Time.realtimeSinceStartup = now;
        JoinStartTick(Harness.World, Harness.Player, now);
    }
    public static void TurnOnForTest(string why = "test") => TurnOn(why);
    public static void SayForTest(string text) => Say(text);
    public static void SetOrderForTest(HostOrder o, string st, string note, string why) => SetOrder(o, st, note, why);
    internal static void DispatchDeliveryForTest(InFlightReport d, bool wasHeld = false, bool sendLate = false, float heldSeconds = 0f)
        => DispatchDelivery(d, wasHeld, sendLate, heldSeconds);

    private static readonly FieldInfo EventQueuePendingField = typeof(EventQueue).GetField("_pending", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo EventQueueInFlightField = typeof(EventQueue).GetField("_inFlight", BindingFlags.Instance | BindingFlags.NonPublic);

    public static List<EventRecord> PendingEventRecordsForTest()
    {
        var list = (List<EventRecord>)EventQueuePendingField.GetValue(S.Events);
        return new List<EventRecord>(list);
    }

    public static List<EventRecord> InFlightEventRecordsForTest()
    {
        var list = (List<EventRecord>)EventQueueInFlightField.GetValue(S.Events);
        return new List<EventRecord>(list);
    }

    public static List<string> EventsSnapshotForTest()
    {
        var pending = PendingEventRecordsForTest();
        var lines = new List<string>(pending.Count);
        long latestSeq = S.Events.LatestResultSeq;
        int lastDec = S.LastDecision?.Report ?? 0;
        for (int i = 0; i < pending.Count; i++)
            lines.Add(AIReportEvents.RenderEvent(pending[i], latestSeq, lastDec));
        return lines;
    }

    // Legacy tests (ExpeditionFlowTests, OrderCompletionTests, UpperPlanTests) complete transport without HTTP Answer.
    // Consumes InFlight events without rolling back _pauseReport so PauseSettle in UpperPlanTests works unchanged.
    public static void CompleteTransport()
    {
        if (S.Delivery != null)
        {
            var d = S.Delivery;
            S.Delivery = null;
            if (d.Req != null) { try { d.Req.Dispose(); } catch { } d.Req = null; }
            S.Events.Answered();
        }
    }

    public static void ResetTransport()
    {
        _isWatchingOverride = null;
        Chat = new AIChatLog();
        _baseOrdersApplied.Clear();
        _planPrefOrdersApplied.Clear();
        _hostGoOn = false;
        _owedFirstSplit = false;
        TestUnixNow = null;
        LastRequestBody = null;
        DisposedRequests = 0;
        BeforeBuildReportHook = null;
        AfterBuildReportHook = null;
        TestCheckGoalHook = null;
        TestStationIntentHook = null;
        TestDropSnapshotHook = null;
        TestDeepKeepHook = null;
        OnUnusedAnswerEnd = null;
        TestApplyBaseHook = null;
        ShareBeforeCallsForTest = 0;
        DeferReturnBeforeCallsForTest = 0;
        BagTidyTestHasGear = false;
        BagTidyTestStanding = false;
        _coopBoardTest.Clear();
        _ansCoopTxnTest = null;
        CoopOnlineForTest = null;
        S.CoopAlert.Clear();
        S.CoopNotices.Clear();
        S.ItemReceived.Clear();
        S.LightweightWake.Clear();
        _mentionWake.Clear();
        TestOnBossDownPeers = null;
        _coopExpireNextAt = 0;
        UnityWebRequest.ResetForTest();
    }

    // Unrelated game-feature boundaries invoked by extracted production methods (each feature has its own tests)
    private sealed class DropView { }
    private static readonly HashSet<string> _baseOrdersApplied = new HashSet<string>();
    private static readonly HashSet<string> _planPrefOrdersApplied = new HashSet<string>(StringComparer.Ordinal);
    private static bool _hostGoOn;
    private static bool _owedFirstSplit;
    private static bool OverlapOn => false;

    private static DropView DropSnapshot(List<PlanStep> steps) { TestDropSnapshotHook?.Invoke(steps); return null; }
    private static void DropNote(DropView v, int cut, string src) { }
    private static void SmeltWaitNote(World server, Entity player, List<PlanStep> steps) { }
    private static void ApplyExtra(List<ExtraGoal> extra) { }
    private static void ApplyAvoid(List<AvoidInput> avoid) { }
    private static bool ApplyBase(World server, Entity player, List<BaseInput> acts, HostOrder from)
        => TestApplyBaseHook != null && TestApplyBaseHook(acts, from);
    private static void ApplyFarmPlanAsk(World server, Entity player, PlanAnswer an, bool talkOnly) { }
    private static bool ChestStepBlocked(World server, Entity player, PlanStep st) => st?.ChestSkip != null;
    private static void StoreRouteMark(World server, Entity player, List<PlanStep> steps) { }
    private static bool StoreRouteFirst(World server, Entity player, float now) => false;
    private static bool OwedStoreFirst(World server, Entity player, float now) => false;
    // In this offline world the bag is the only stock. ReceiveFill walks the actual plan and calculates shortages.
    private static List<PlanStep> PlanFrom(World server, Entity player, int i, ref PlanWorld w, AITunnel.MaterialPlans materialPlans = null)
    {
        w = new PlanWorld();
        foreach (var item in AIBody.InventoryCounts(server, player))
            w.BagMaterial[item.Key.ToString()] = w.BagTotal[item.Key.ToString()] = item.Value;
        var steps = S.Plan.Steps();
        return steps.GetRange(i, steps.Count - i);
    }
    private static void ShareSetFront(World server, Entity player) => TestShareSetFrontHook?.Invoke(server, player);
    internal static bool DeferForIdleDepositForTest(World server, Entity player) => DeferForIdleDeposit(server, player);
    internal static void TickDeferredCurrentStepForTest(World server, Entity player, float now)
    {
        if (PrepareDeferredCurrentStep(server, player)) StartCurrentStep(server, player, now);
    }
    private static void DeferReturnFront(World server, Entity player) { }
    private static List<PlanStep> OverlapCheckBeforeSet(World server, Entity player, List<PlanStep> steps) => steps;
    private static void OverlapNotesAfterSet() { }
    private static void OverlapOwnPlan(World server, Entity player, bool overlapAnswer) { }
    private static bool StationIntentFilter(World server, Entity player, List<PlanStep> steps, bool stale, out string allWhy) { allWhy = null; return false; }
    private static void StationIntentReset() { S.SI.Clear(); }
    private static void FindReset() { S.FindAlert.ReleaseAll(out _); }
    private static void FindTold(List<(int id, int x, int y)> keys) { }
    private static void UnusedAnswerEnd(int report, bool taken) { OnUnusedAnswerEnd?.Invoke(report, taken); }
    private static void UnusedGearPending(PlanAnswer an, bool talkOnly) { }
    internal static string CheckGoalForTest(World w, Entity p, PlanStep st, int count) => CheckGoal(w, p, st, count);
    internal static string CheckReasonForTest(World w, Entity p, List<PlanStep> steps, out int cut, out string cutWhy)
        => CheckReason(w, p, new PlanAnswerJ { decision = "set", @for = new PlanForJ { report = _reqReport, goal_rev = AIBrain.GoalRevision } }, steps, 0f, out _, out cut, out cutWhy, out _);
    // the hook receives the count the caller passed (st.Count or st.GoalCount), not the step's own
    private static string CheckGoal(World w, Entity p, PlanStep st, int count)
    {
        string d = st.Do, item = st.Item;
        if (TestCheckGoalHook != null) return TestCheckGoalHook(d, item, count);
        // sleep and use check form only at acceptance; non-usable items block immediately at execution.
        if (d == "sleep" || d == "use")
        {
            var formStep = new PlanStep(d, item, count, st.Where, st.Keep, st.Slot, st.Mode, st.Second, st.MaxCount, st.MaxOrder) { Slots = st.Slots, All = st.All, SlotsInvalid = st.SlotsInvalid, AllInvalid = st.AllInvalid, AllGiven = st.AllGiven, CountGiven = st.CountGiven, From = st.From, FromInvalid = st.FromInvalid };
            return StepForm(formStep);
        }
        // look / sort_chest: the production CheckGoal's branch — the real StepForm, then whether the where names a known chest
        if (AIChestPointRules.IsVerbWire(d))
            return StepForm(new PlanStep(d, item, count, st.Where, st.Keep, st.Slot, st.Mode, st.Second, st.MaxCount, st.MaxOrder) { Slots = st.Slots, All = st.All, SlotsInvalid = st.SlotsInvalid, AllInvalid = st.AllInvalid, AllGiven = st.AllGiven, CountGiven = st.CountGiven, From = st.From, FromInvalid = st.FromInvalid, OtherField = st.OtherField })
                ?? AIStepRefusal.WhereWords(AIInventory.ChestPointKnownWhy(w, p, st.Where));
        if (d != "drop") return null;
        var step = new PlanStep(d, item, count, st.Where, st.Keep, st.Slot);
        var form = StepForm(step);
        if (form != null) return form;
        AIBrain.TryItemPublic(item ?? "", out var id, out _);
        return CheckDrop(w, p, id, AIInventoryGoalForm.CountFor(GoalKind.Drop, count), st.Where, st.Slot);
    }

    private static bool HostStoreGoOn(World server, Entity player, string trigger, string goalText, string source) => false;
    private static void PublishShareWalk(World server, Entity player, PlanWorld w = null) { }
    private static bool StationIntentOn => true;
    // the base facility ledger's side of the planner (AIPlanner.Facility.cs; its rules: core-tests FACILITYLEDGER)
    private static void FacilityClaim(string src) { }
    private static void FacilityClaimSpills(string src, int fromIndex = -1) { }
    private static void FacilityReleaseSpills(int skipFromIndex = -1) { }
    private static void ApplyGone(PlanAnswer an, List<PlanStep> set) { }
    private static string FacilityFact(string d, string item, string where, string mode) => "";
    private static void StationIntentRow(World server, Entity player, long ms) { }
    private static bool SiMadeAt(World server, Entity player, string item, string kind) => false;
    private static bool SiHasNow(string kind, string baseId) => false;
    private static void StationIntentTaken(World server, Entity player, float now, SiAt at)
    {
        TestStationIntentHook?.Invoke(at.ToString());
        string note = null;
        StationIntentTaken(server, player, now, at, ref note);
    }
    private static void K1TakeDone(float now) { }
    private static void K1CloseWaitOnPlanSet(float now) { }
    private static bool K1PutBack(World server, Entity player, float now, string end, K1PutBackKind kind, double elapsedSec = 0d, double leftAtStartSec = 0d, string trigger = "", string detail = "", bool orphaned = false) => false;
    private static bool C5Fill(World server, Entity player, PlanStep st, string why) => false;
    private static void StartCurrentStep(World server, Entity player, float now) => TestStartCurrentStepHook?.Invoke(server, player, now);
    private static void OverlapPutDone(string source, string goalText) { }
    private static bool OverlapSendNow(World server, Entity player, float now) => true;
    private static bool AtAnyBase(World server, Entity player) => true;
    private static bool AtMainBase(World server, Entity player) => true;
    private static void PickupAfterDone(World server, Entity player, string goalText, string source) { }
    private static readonly GearJudgedSlot _unusedWorld = new GearJudgedSlot();
    private static GearJudged UnusedJudged() => _unusedWorld.J;
    private static long UnusedUnix => UnixNow;
    private static void UnusedSave() { }
    private sealed class GearMoves
    {
        public readonly Dictionary<PlanStep, GearMove> Steps = new Dictionary<PlanStep, GearMove>();
    }
    private static readonly GearMoves UMove = new GearMoves();
    internal static GearJudged MarkTidyGearForTest(PlanStep row, GearPiece piece, Judge mark)
    {
        _unusedWorld.Reset("fixture");
        _unusedWorld.J = new GearJudged();
        _unusedWorld.J.Answer(piece, mark, 42, piece.Owner, UnixNow);
        UMove.Steps.Clear();
        UMove.Steps[row] = new GearMove { Key = piece.Key, Item = piece.Item, Slot = piece.Slot, Value = mark, To = row.Where, ToKey = row.Where };
        return _unusedWorld.J;
    }
    private static PlanStep ShareBeforeStep(World server, Entity player, PlanStep st, bool doneFirst = false) { ShareBeforeCallsForTest++; return st; }
    private static PlanStep DeferReturnBefore(World server, Entity player, PlanStep st) { DeferReturnBeforeCallsForTest++; return st; }
    private static void SoftSkip(World server, Entity player, PlanStep st, string kind, string why) { }
    private static void RouteDone(World server, Entity player, PlanStep st) { }
    private static void RouteFlush() { }
    private static void RouteFlushIdle(bool replaced = false) { }
    private static bool CoveredTakeGate(World server, Entity player, PlanStep st) => false;
    private static bool ChestStepGate(World server, Entity player, PlanStep st) => false;
    private static List<PlanStep> TidyRows(World server, Entity player, out ChestBlock block)
    {
        block = null;
        return new List<PlanStep>();
    }
    private static bool StoreRouteGate(World server, Entity player, ref PlanStep st, float now) => LockRecheck(server, player, st, S.Plan.KindOf(st));   // its first look alone
    private static bool OwedStoreGate(World server, Entity player, PlanStep st) => false;
    private static void BagTidyAfterAnswer(string decision, bool stopped) { }
    private static void BagTidyMissing(PlanStep st, string bad) { }
    private static void IdleStart(World server, Entity player, string why, bool afterDone = false, bool endReport = true) { }

    private static readonly AICoopBoard _coopBoardTest = new AICoopBoard();
    private static CoopApplyTxn _ansCoopTxnTest;
    public static AICoopBoard CoopBoardForTests => _coopBoardTest;
    public static List<CoopMemberInfo> CoopOnlineForTest;
    private static AICoopBoard _coopBoard => _coopBoardTest;
    private static string ResolveMemberId(string name) => ResolveTestMemberId(name, CoopOnlineForTest);
    private static bool TryResolveActiveGrave(World server, string where, out int gx, out int gy, bool recovery = false)
    {
        gx = gy = 0;
        string w = AILifeGoalForm.Text(where);
        bool hasWhere = false;
        int wx = 0, wy = 0;
        if (w != null)
        {
            if (!AIPlaces.Parse(w, out var place, out _) || !(recovery ? place.HasTile : place.Kind == "tile")) return false;
            hasWhere = true;
            wx = place.X;
            wy = place.Y;
        }
        else if (!recovery) return false;
        var known = AIGrave.Visible.ConvertAll(g => new AIGraveRules.Known { X = g.tile.x, Y = g.tile.y });
        int index = AIGraveRules.Pick(known, hasWhere, wx, wy);
        if (index < 0) return false;
        gx = known[index].X;
        gy = known[index].Y;
        return true;
    }

    internal static string CheckFollowGoal(World server, Entity player, string where) => null;

    private static void ClearCoopTxn() { _ansCoopTxnTest = null; }

    private static string ResolveTestMemberId(string raw, List<CoopMemberInfo> online)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string t = raw.Trim().ToLowerInvariant();
        if (online != null)
        {
            for (int i = 0; i < online.Count; i++)
                if (string.Equals(online[i].Id, t, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(online[i].Name, raw.Trim(), StringComparison.OrdinalIgnoreCase))
                    return online[i].Id;
        }
        switch (t)
        {
            case "claude": case "클로드": return "claude";
            case "gpt": case "chatgpt": case "codex": case "openai": case "gpt5": case "지피티": case "챗지피티": return "gpt";
            case "gemini": case "agy": case "제미나이": case "제미니": return "gemini";
            case "grok": case "그록": return "grok";
            default: return null;
        }
    }

    private static void ApplyCoop(
        World server, Entity player, List<CoopInput> inputs, string decision,
        bool talkOnly, bool refusedAll, float now)
    {
        _ansCoopTxnTest = null;
        var cur = AIAgent.Cur;
        if (cur == null || inputs == null || inputs.Count == 0) return;
        var online = CoopOnlineForTest ?? new List<CoopMemberInfo> { new CoopMemberInfo(cur.Id, cur.Name) };
        _ansCoopTxnTest = AICoopApply.ApplyBatch(
            _coopBoardTest,
            cur.Id,
            cur.Name,
            inputs,
            decision,
            talkOnly,
            refusedAll,
            online,
            now,
            raw => ResolveTestMemberId(raw, online),
            raw => AIBrain.TryItemPublic(raw, out ObjectID oid, out _) && oid != ObjectID.None ? oid.ToString() : null,
            (string w, out int gx, out int gy) => TryResolveActiveGrave(server, w, out gx, out gy),
            AITimelineSeq.Next,
            NoteRejected,
            null,
            why => AIPlayerSpikeMod.Log($"COOP {cur.Name}: refused notice sent ({why})"));
        if (decision != "set") LinkEscortGrave(server);
    }

    private static void RollbackCoopCommit(float now)
    {
        var txn = _ansCoopTxnTest;
        _ansCoopTxnTest = null;
        AICoopApply.RollbackCommit(
            _coopBoardTest,
            txn,
            now,
            NoteRejected,
            why => AIPlayerSpikeMod.Log($"COOP {txn?.ActorName}: rollback refused notice sent ({why})"));
    }

    internal static void OnCoopAnswerApplied(string actorId, long timelineSeqAtGather, float now)
    {
        if (!string.IsNullOrEmpty(actorId)) _coopBoardTest.ReleaseWaitingReply(actorId, timelineSeqAtGather, now);
    }
    internal static void UnusedEnded(JudgedEntry mark) { }
    internal static void DeepGearApply(World server, Entity player, DeepReply deep) { }
    private static Dictionary<int, SlotPin> BagSlotsNow(World server, Entity player) => null;
    private static void PinSlots(List<PlanStep> steps) { }
    // the steps and how many of them can be taken → the words asking for the kept gear in them
    public static Func<List<PlanStep>, int, string> TestDeepKeepHook;
    private static string DeepKeepConfirm(World server, Entity player, List<PlanStep> steps, int taken) => TestDeepKeepHook?.Invoke(steps, taken);
    internal static void UnusedRepaired(ObjectID item, int variation, int slot, int dur) { }
    internal sealed class BossCrisisState { public void Reset() { } }
    public static Action<string, HashSet<string>> TestOnBossDownPeers;
    private static void NotifyPeersBossDown(string downId, string downName, float now, HashSet<string> activeCoopPeers)
        => TestOnBossDownPeers?.Invoke(downId, activeCoopPeers);
    internal static void TryApplyBossExplicitRetreatForGoal(World server, Entity player, AIGoal goal, string source) { }

    // Retreat parameter hooks (pure in-memory mirror of AIPlanner.Retreat.cs; no disk I/O in offline execution tests).
    internal static void TakeDeepRetreat(DeepReply deep)
    {
        if (deep != null && deep.HasRetreat)
            S.Retreat.TakeDeep(deep.RetreatAt, deep.RetreatSceneAt, deep.RetreatClear, in deep.Retreat, out _);
    }

    internal static void ApplySurfaceRetreatOnSet(PlanAnswer an, string src, float meX, float meZ, InFlightReport delivery, int curDowns)
    {
        var store = S.Retreat;
        if (delivery != null && (store.DownSeq != delivery.RetreatDownSeqAtGather || curDowns != delivery.Downs)) return;
        bool inBase = AIWayLayer.Memory.InBase(meX, meZ);
        bool hasRetreat = an != null && an.HasRetreat;
        bool clear = an != null && an.RetreatClear;
        var patch = an != null ? an.Retreat : default(CombatRetreatPatch);
        store.ApplySurfaceOnSet(hasRetreat, clear, in patch, src, inBase, delivery != null ? delivery.RetreatDownSeqAtGather : -1);
    }

    internal static void ApplySurfaceRetreatOnKeep(PlanAnswer an, string bindSrc, float meX, float meZ, InFlightReport delivery, int curDowns)
    {
        if (an == null || !an.HasRetreat || string.IsNullOrEmpty(bindSrc)) return;
        var store = S.Retreat;
        if (delivery != null && (store.DownSeq != delivery.RetreatDownSeqAtGather || curDowns != delivery.Downs)) return;
        bool inBase = AIWayLayer.Memory.InBase(meX, meZ);
        store.ApplySurfaceOnKeep(true, an.RetreatClear, in an.Retreat, bindSrc, inBase, delivery != null ? delivery.RetreatDownSeqAtGather : -1);
    }

    internal static void OnGoalClearedRetreat(string clearedSource)
    {
        bool ownedByPlan = !string.IsNullOrEmpty(clearedSource)
            && (S.Plan.Owns(clearedSource) || string.Equals(clearedSource, S.Plan.KeepsSource, StringComparison.Ordinal));
        S.Retreat.OnGoalCleared(clearedSource, ownedByPlan);
    }

    internal static void OnGoalSetRetreat(string newSource)
    {
        bool ownedByPlan = !string.IsNullOrEmpty(newSource)
            && (S.Plan.Owns(newSource) || string.Equals(newSource, S.Plan.KeepsSource, StringComparison.Ordinal));
        S.Retreat.OnGoalSet(newSource, ownedByPlan);
    }

    internal static void OnPlanEndedRetreat(string endedSource = null) => S.Retreat.OnPlanEnded(endedSource);

    internal static void OnPlayerDownRetreatReset(long downUnixMs)
    {
        if (S.Retreat.OnPlayerDown(downUnixMs, out var clearedKeys) && clearedKeys.Length > 0)
        {
            var parts = new string[clearedKeys.Length];
            for (int i = 0; i < clearedKeys.Length; i++) parts[i] = clearedKeys[i] + "=0";
            string detail = string.Join(", ", parts) + " 해제(기본값 복귀)";
            long evUnix = downUnixMs > 0 ? downUnixMs / 1000L : UnixNow;
            AddEventRecord(EventRecord.PolicyRetreatDeathCleared(detail, evUnix), force: true);
        }
    }

    internal static StepScriptParams StepParamsFor(string memberId)
    {
        var agent = !string.IsNullOrEmpty(memberId) ? AIAgent.ById(memberId) : AIAgent.Cur;
        if (agent == null || ReferenceEquals(agent, AIAgent.Cur)) return S.Retreat.StepParams;
        var st = agent.Peek<State>(AISlot.Planner);
        return st != null ? st.Retreat.StepParams : RetreatPolicyStore.DefaultStepParamsShared;
    }

    internal static FightSpotParams FightSpotParamsFor(string memberId)
    {
        var agent = !string.IsNullOrEmpty(memberId) ? AIAgent.ById(memberId) : AIAgent.Cur;
        if (agent == null || ReferenceEquals(agent, AIAgent.Cur)) return S.Retreat.FightSpotParams;
        var st = agent.Peek<State>(AISlot.Planner);
        return st != null ? st.Retreat.FightSpotParams : FightSpotParams.Default;
    }
}

public static partial class AIShare
{
    internal static ChestRoleTable UnusedRoles;   // the main base's roles (null: not read)
    internal static ChestRoleTable UnusedMainRoles(World server, out string mainId, out List<SortChest> rows) { mainId = "main"; rows = AIChestSortBase.Rows(mainId, out _); return UnusedRoles; }
    internal static List<PlanStep> DepositSteps(bool first) => null;
    internal static void TidyPut(string item, string where) => AIPlanner.Cur.BagTidy.Put(item, false, where, Time.realtimeSinceStartup);
    internal static ShareKind KindOn(World server, ObjectID id) => id == ObjectID.CopperBreastArmor || id == ObjectID.CopperSword ? ShareKind.Tool : ShareKind.Material;
    internal static void DeferLock(World server, Entity player, string item) => Harness.Trace.Add("defer-lock " + item);
    internal static List<ShareBase> SharedBases() => new List<ShareBase>();
    internal static int LockCap(string item, int n, int bag, int chestBase) => n;
    internal static void TidyFailed(string source, string item, ErrandFailKind fail) => Harness.Trace.Add("tidy-failed " + item);
    public static Func<int, int, bool> TestInBase;
    internal static bool InSharedBase(int x, int y) => TestInBase?.Invoke(x, y) ?? false;
}

public static partial class AISmelt
{
    internal static IReadOnlyList<OwedBatchSnap> OwedAfterStep(string source, string goalText) => null;
}

internal static class AIUnusedGearFacts
{
    internal static GearFacts Bag;
    internal static GearFacts Read(World world, Entity player, bool chests, out string why) { why = ""; return Bag ?? new GearFacts(); }
}

internal static class AIChestSortBase
{
    internal static SortChest UnusedChest;
    internal static List<SortChest> Rows(string mainId, out bool live)
    {
        live = true;
        return new List<SortChest> { UnusedChest };
    }
}

public static partial class AIBrain
{
    public static int GoalRevision => AIGoals.GoalRevision;
    internal static void EndDuringApplyForTest(AISkill skill, float now)
    {
        bool before = _applying;
        _applying = true;
        try { OnSkillEnded(skill, now); }
        finally { _applying = before; }
    }
    public static bool TryItemPublic(string s, out ObjectID id, out string name) => AIGoals.TryItemPublic(s, out id, out name);
    public static bool TryDeclaredItemPublic(string s, out ObjectID id, out string name) => AIGoals.TryDeclaredItemPublic(s, out id, out name);
}

namespace UnityEngine.Networking
{
    public class UploadHandlerRaw { public readonly byte[] Bytes; public UploadHandlerRaw(byte[] bytes) { Bytes = bytes; } }
    public class DownloadHandlerBuffer { public string text = ""; }
    public class UnityWebRequest
    {
        public enum Result { InProgress, Success, ConnectionError, ProtocolError, DataProcessingError }

        public static Action OnSend;
        public static Action<UnityWebRequest> ConfigureNext;
        public static readonly Queue<Action<UnityWebRequest>> ScriptedResponses = new Queue<Action<UnityWebRequest>>();
        public static int SendCalls;
        public static UnityWebRequest LastSent;
        public static UnityWebRequest LastCreated;

        public UploadHandlerRaw uploadHandler;
        public DownloadHandlerBuffer downloadHandler;
        public int timeout;
        public Result result = Result.InProgress;
        public long responseCode;
        public string error = "";
        public bool isDone;
        public bool Aborted;
        public bool Disposed;
        public int InstanceSendCalls;

        public UnityWebRequest(string url, string method)
        {
            if (!url.StartsWith("offline://")) throw new Exception("Live request forbidden in execution tests");
            LastCreated = this;
        }
        public static UnityWebRequest Get(string url) => new UnityWebRequest(url, "GET");
        public void SetRequestHeader(string key, string value) { }
        public void Abort() { Aborted = true; }
        public void Dispose()
        {
            if (!Disposed) { Disposed = true; AIPlanner.DisposedRequests++; }
        }
        public void SendWebRequest()
        {
            OnSend?.Invoke();
            InstanceSendCalls++;
            SendCalls++;
            LastSent = this;
            AIPlanner.LastRequestBody = uploadHandler != null ? System.Text.Encoding.UTF8.GetString(uploadHandler.Bytes) : null;
            Harness.Trace.Add("offline transport called");
            if (ScriptedResponses.Count > 0) ScriptedResponses.Dequeue()?.Invoke(this);
            else ConfigureNext?.Invoke(this);
        }
        public static void ResetForTest()
        {
            OnSend = null;
            ConfigureNext = null;
            ScriptedResponses.Clear();
            SendCalls = 0;
            LastSent = null;
            LastCreated = null;
        }
    }
}
