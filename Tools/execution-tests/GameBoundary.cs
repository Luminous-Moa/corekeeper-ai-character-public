// Game-side features the linked game files (AIGoals, AIExpedition) and the extracted members call. Each has its own tests;
// here each does nothing, as when it is off or has nothing to do. Core is linked whole (ExecutionTests.csproj).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static class AIRecords { public static AIRecordWriter Writer = AIRecordWriter.Inline; }   // default inline; tests may plug an async writer to hold a report barrier
public static partial class AIDetonate
{
    public static bool Waiting, Locked;
    public static float BlastBlockAt = -999f;
    internal static bool ScriptRow(World server, Entity player, TunnelPlan plan, AIObservation obs, out int2 tile, out string key, out string why)
    { tile = default; key = why = ""; return false; }
    internal static AICandidate ScriptCandidate(AICandidate dig, string key, string clusterKey) => throw new InvalidOperationException("Unexpected detonation");
    public static bool LockedFor(AIAgent a) => LockedForTest?.Invoke() ?? false;
    internal static bool RefuseStart(AISkill s, float now)
    {
        if (!Locked) return false;
        s.Status = SkillStatus.Failed;
        s.Reason = "시한 잠금(폭발 벽에서 물러나는 중)";
        return true;
    }
    internal static bool DeferStop(World server, Entity player, float now, string reason, bool hard) => false;
}
public static partial class AIBase
{
    private sealed class State
    {
        public bool errandFailHas, errandFailed, errandFailUnseen;
        public int2 errandFailTile;
        public string errandFailWhy = "", errandFailKey = "", errandFailMode = "";
        public ObjectID errandFailItem = ObjectID.None;
        public AIGoal errandFailGoal;
        public ErrandFailKind errandFailKind;
    }
    private static readonly Dictionary<string, State> _states = new Dictionary<string, State>(StringComparer.Ordinal);
    private static State S
    {
        get
        {
            string id = AIAgent.Cur?.Id ?? "";
            if (!_states.TryGetValue(id, out var st)) _states[id] = st = new State();
            return st;
        }
    }
    public static void SealNeeds() { }
    // the chest a look goal just opened (the report's line): what the craft rules noted
    public static int2 LookedTile; public static long LookedUnix;
    internal static void NoteLooked(int2 tile, long unix) { LookedTile = tile; LookedUnix = unix; }
    public static int ButtonChestNotes;
    public static void NoteButtonChests(World server, Entity player, Entity station) { ButtonChestNotes++; }
    public static bool TestBasesLoaded = true;
    public static AIWorldBaseSet TestBaseSet = new AIWorldBaseSet();
    private static int _mainMoveVersion;
    internal static int MainMoveVersion => _mainMoveVersion;
    internal static bool BasesLoaded(string w) => TestBasesLoaded;
    public static (bool set, int x, int y, long unix) WorldBase() => TestBaseSet.MainBase();
    public static BaseChange TestMoveMain(int x, int y, bool core = false)
    {
        var c = AIWorldBaseRules.Apply(TestBaseSet, AIWorldBaseRules.MoveMain, x, y, core, AIPlanner.UnixNowForTest, "호스트", 20f);
        if (AIWorldBaseRules.EffectiveMainMoved(c)) _mainMoveVersion++;
        return c;
    }
    public static void ResetForTest()
    {
        _states.Clear();
        LookedTile = default;
        LookedUnix = 0;
        ButtonChestNotes = 0;
        TestBasesLoaded = true;
        TestBaseSet = new AIWorldBaseSet();
        _mainMoveVersion = 0;
    }
}   // the chest tree's needs + real errand-fail state extracted into DestApproachBoundary.cs
public class StubWorkSkill : AISkill
{
    public override bool Start(World server, Entity player, float now) => true;
    public override BodyInput Tick(World server, Entity player, float now) => BodyInput.Idle;
}
public sealed class SleepSkill : StubWorkSkill
{
    public bool SawSleep;
    public int ConfirmedWork => SawSleep ? 1 : 0;
    public bool FailOnStart;
    public string StartFailReason = "침대가 없음";
    private bool _cleaned;
    public SleepSkill(string key = "sleep:1:1") { Name = "침대에서 자기"; Key = key ?? "sleep:1:1"; }
    public override bool Start(World server, Entity player, float now)
    {
        if (FailOnStart) { Status = SkillStatus.Failed; Reason = StartFailReason; return false; }
        return true;
    }
    public override void Cleanup(World server)
    {
        if (_cleaned) return;
        _cleaned = true;
        Reason = $"{Reason} — 잠듦 확인 {(SawSleep ? "예" : "아니오")}";
    }
}
public sealed class InventorySkill : StubWorkSkill
{
    public AIInventoryMove Move;
    public bool IsSalvageTake => Move != null && Move.salvageTake;
    public bool DirectUse => Move != null && Move.mode == "use" && Move.goal != null && Move.goal.kind == GoalKind.Use;
    public bool DirectUseScanItem;
    public bool DirectUseEarlyDone;
    public int UncommittedUseWork => DirectUse ? Math.Max(0, ConfirmedWork - _useCommittedWork) : 0;
    internal bool DirectUseMatchesGoal(AIGoal g) => DirectUse && g != null && ReferenceEquals(Move?.goal, g);
    internal (int from, int to) UseSwap(World world, Entity player) => (-1, -1);
    private int _useCommittedWork;
    public bool PreSendSightLost;
    public bool UseInputSent;
    public int ConfirmedWork;
    public bool FailOnStart;
    public string StartFailReason = "교환 요청 큐에 넣지 못함";
    public int CompletedCalls, AteCalls;
    // A chest errand's facts as the product's InventorySkill keeps them to its end (its mode, the kind of the goal its move is
    // bound to, how it failed, the sort's request and time limit); the tests end the errand with the *ForTest calls below.
    public string ErrandMode => Move != null && AIInventory.Errand(Move.mode) ? Move.mode : "";
    public ObjectID ErrandItem => Move != null && AIInventory.Errand(Move.mode) ? Move.errandItem : ObjectID.None;
    public int ErrandRemaining => Move != null && AIInventory.Errand(Move.mode) ? Math.Max(0, Move.count - ConfirmedWork) : 0;
    public GoalKind MoveGoalKind => Move?.goal?.kind ?? GoalKind.None;
    public ErrandFailKind ErrandFail;
    public bool ErrandUnseen, SortRequested, SortTimedOut;
    public bool DirectUnconfirmed => SortTimedOut && MoveGoalKind == GoalKind.SortChest;
    public AIGoal ErrandGoal;   // the goal the errand started under (a failed end is recorded under it)
    internal void RebindErrandGoal(AIGoal g)
    {
        if (ErrandMode == "") return;
        Move.goal = g;
        if (ErrandGoal != null) ErrandGoal = g;
    }
    internal void RebindDirectUseGoal(AIGoal g)
    {
        if (!DirectUse || g == null || g.kind != GoalKind.Use) return;
        Move.goal = g;
    }
    // a failed end: recorded for the chest as the product's ErrandEnd does, except the sort's time limit under a sort_chest goal
    public void FailErrandForTest(string reason, ErrandFailKind kind = ErrandFailKind.Other, bool unseen = false)
    {
        Status = SkillStatus.Failed; Reason = reason ?? "";
        ErrandFail = kind; ErrandUnseen = kind == ErrandFailKind.WalkBlocked && unseen;
        if (!DirectUnconfirmed) AIBase.ErrandEnded(Move.errandTile, Reason, ErrandGoal, true, kind, Key ?? "", unseen, Move.mode, Move.errandItem);
    }
    public void TimeOutSortForTest(string reason) { SortRequested = true; SortTimedOut = true; FailErrandForTest(reason); }
    public void DoneErrandForTest(string reason) { Status = SkillStatus.Done; Reason = reason ?? ""; ConfirmedWork = 1; }
    private bool _cleaned;
    public InventorySkill(AIInventoryMove move = null) { Move = move; Name = "가방 조작"; Key = move?.key ?? "inventory:use"; }
    public override bool Start(World server, Entity player, float now)
    {
        if (FailOnStart) { Status = SkillStatus.Failed; Reason = StartFailReason; return false; }
        if (ErrandMode != "") ErrandGoal = AIGoals.Goal;
        return true;
    }
    public void RecordConsumedForTest(int amount, string reason, bool isFood = true)
    {
        UseInputSent = true;
        ConfirmedWork = amount;
        _useCommittedWork = Math.Max(0, amount);
        CompletedCalls++;
        if (isFood) AteCalls++;
        if (amount > 0) AIInventory.MovedForTake += amount;
        AIInventory.Observed = true;
        AIInventory.LastResultText = reason ?? "";
        Status = SkillStatus.Done;
        Reason = reason ?? "";
    }
    public override void Cleanup(World server)
    {
        if (_cleaned) return;
        _cleaned = true;
        if (DirectUse && Status == SkillStatus.Cancelled)
            Reason = $"{Reason} — {(UseInputSent ? "사용 입력을 보낸 뒤 결과 확인 전에 끝남" : "사용 입력을 보내기 전에 끝남")}";
        if (Status == SkillStatus.Cancelled && (ErrandMode == "errand_look" && MoveGoalKind == GoalKind.Look || ErrandMode == "errand_sort" && MoveGoalKind == GoalKind.SortChest))
            Reason = $"{Reason} — {(ErrandMode == "errand_look" ? "상자를 열어 보기 전에 끝남" : SortRequested ? "정렬 요청을 보낸 뒤 결과 확인 전에 끝남" : "정렬 요청을 보내기 전에 끝남")}";
    }
}
public sealed class CraftSkill : StubWorkSkill { }
public sealed class SmeltSkill : StubWorkSkill { }
public sealed class PlaceSkill : StubWorkSkill { public bool TileFault; public bool PressRefused; public bool BodyBlocked; }
public sealed class PlaceTilesSkill : StubWorkSkill { }
public sealed class CookSkill : StubWorkSkill { public bool IsClearout; }
public static class AICombatChoices { public static int N; public static bool On; public static float AllKilledAt = -999f; public static void End(string why) { On = false; } }
public static partial class AIShare
{
    internal static List<ObjectID> AvailWallBag(World w, Entity p) => new List<ObjectID>();
    internal static void DeferIdleYield() { }
    internal static void DeferIdleEnded(bool ok) { }
    internal static void OwedStoreEnded(PlanStep cur, bool done) { }
    internal static ShareWalk MyWalk => null;
    public static Func<PlanStep, int, string, ExpandResult> TestStoreRouteExpandHook;
    public static string LastRouteAsked;
    public static Func<PlanStep, bool> TestOwedStoreIsRoutedHook;
    public static string TestOwedStoreHeldText = "다른 멤버 몫 보유 중";
    internal static ExpandResult StoreRouteExpand(World server, Entity player, PlanStep st, int moved, out StoreAsk ask, string skipWhere = null, ICollection<string> avoidedChests = null, string asked = null)
    {
        ask = null; LastRouteAsked = asked;
        return TestStoreRouteExpandHook != null ? TestStoreRouteExpandHook(st, moved, skipWhere) : null;
    }
    internal static bool OwedStoreIsRouted(PlanStep st) => TestOwedStoreIsRoutedHook != null && TestOwedStoreIsRoutedHook(st);
    internal static string OwedStoreHeld(World server, Entity player, PlanStep st, OwedSplit split, string why = null) => why ?? TestOwedStoreHeldText;
    internal static OwedStoreHeldFact OwedStoreHeldOf(World server, Entity player, PlanStep st, OwedSplit split, OwedStoreHeldKind kind = OwedStoreHeldKind.SingleNoChest, ChestTableAge tableAge = null, StoreFullChests fullAt = null)
        => new OwedStoreHeldFact(kind, st?.Item ?? "", 1, 0, tableAge: tableAge, fullAt: fullAt);
    public static void ResetForTest()
    {
        TestStoreRouteExpandHook = null;
        TestOwedStoreIsRoutedHook = null;
        TestOwedStoreHeldText = "다른 멤버 몫 보유 중";
        TestInBase = null;
    }
}
public static partial class AIBrain
{
    internal static void DigFillDebtEnded(AISkill s) { }   // the base wall dig-and-fill
    private static void InstantDoneNote(AISkill s, float now) { }   // the walk already there
    internal static (int x, int y, string key)? MoveScriptDestInfo(string runKey) => null;
    internal static void GatherMoreCount(World server, Entity player, int count) { }   // gathermore
}
public static partial class AIShare   // chest sorting, store routes, shares, tidy (AIShare.*.cs)
{
    internal static bool OwedHostStore(World server, Entity player, ObjectID item, int count, int keep, int slot, ref string where, out string why) { why = null; return true; }
    public static bool HostStoreRoute(World server, Entity player, ObjectID item, ref int n, ref int keep, int slot, ref string destination, bool owedRouted = false) => true;
    public static void HostStoreBound(AIGoal g) { }
    public static bool IsChestItem(World server, ObjectID id) => false;
    public static ShareBase StandingBase(float x, float y) => default;
    internal static bool StoreBase(World server, Entity player, string where, out ShareBase b) { b = default; return false; }
    public static ChestPlaceDecision ChestPlaceCheckAt(World server, int x, int y, bool craft, ObjectID item = ObjectID.None, string source = null) => new ChestPlaceDecision();
    public static void ChestTaken(ChestPlaceDecision d) { }
    internal static void BindShown(string source) { }
}
public static class AIBaseStockReader
{
    public static bool SureTilesResult = true;
    public static bool MoveHeldResult = true;
    public static readonly List<(string key, bool cond)> MoveHeldCalls = new List<(string, bool)>();
    public static Func<int, int, bool> SureTiles(World w) => (_, __) => SureTilesResult;
    public static bool MoveHeld(string key, bool condition, long nowMs)
    {
        MoveHeldCalls.Add((key, condition));
        return condition && MoveHeldResult;
    }
    public static void Reset() { SureTilesResult = true; MoveHeldResult = true; MoveHeldCalls.Clear(); }
}

public static partial class AIMaintenance   // maintenance boundary + verbatim extracted Abandon/AutoAbandonLost/CheckSalvageStationGone/Results/ReadMaintenanceState
{
    internal sealed class Pending
    {
        public long Run;
        public MaintenanceRequest Request;
        public ContainedObjectsBuffer Current;
        public bool PutConfirmed;
        public bool TakeConfirmed;
        public bool TakeArrivedSeen;
        public int HeldBeforeTake;
        public string OwnTakeDone;
        public string Leftover;
        public bool Upgraded;
        public bool Posted;
        public int PostedRev = -1;
        public string PostedKind = "";
        public string Observation = "";
        public int RetainRunId;
        public string Lost;
        public bool LostFresh;
        public string AutoNote = "";
        public JudgedEntry Mark;
        public readonly Dictionary<ObjectID, int> NearBefore = new Dictionary<ObjectID, int>();
        public bool DrewNear => NearBefore.Count > 0;
        internal void SetObservation(string obs) { Observation = obs ?? ""; RetainRunId = 0; }
        internal void RetainSalvageInput() { Posted = false; PostedKind = "put"; }
    }

    internal sealed class PendingHandle
    {
        internal readonly Pending Value;
        internal PendingHandle(Pending p) { Value = p; }
    }

    internal sealed class SalvageEnd
    {
        public AIGoal Goal;
        public int Stage;
        public string Fact = "";
    }

    private sealed class State
    {
        public World World;
        public Entity Player;
        public Pending Pending;
        public Pending Repair;
        public Pending Salvage;
        public GoalRepairState RepairGoal;
        public GoalSalvageState SalvageGoal;
        public SalvageEnd SalvageEnded;
        public int LastResultRev = -1;
        public MaintenanceShortageFact LastShortage;
        public MaintenanceResultFact LastResultFact;
        public string LastResult
        {
            get => AIMaintenanceFacts.RenderResult(LastResultFact);
            set => RecordCheckFail(this, value);
        }
    }

    private static readonly Dictionary<AIAgent, State> States = new Dictionary<AIAgent, State>();
    public static Action<World, Entity> ObservePendingHook;
    public static Func<World, Entity, MaintenanceRequest, string> StaleHook;
    public static bool SameOriginalGoalResult;
    public static string QueueReadyResult;
    public static bool AtTileResult;
    public static Entity FindAtResult = Entity.Null;
    public static int RebindSalvageCalls;
    public static bool ResumesItResult;

    private static string Stale(World world, Entity player, MaintenanceRequest request) => StaleHook != null ? StaleHook(world, player, request) : null;
    private static bool SameOriginalGoal(Pending p) => SameOriginalGoalResult;
    private static string QueueReady(World world, Entity player, Pending p, bool exactInput) => QueueReadyResult;
    private static bool Station(World world, Entity player, Entity station, ObjectID id, out int2 tile, out int input, out string why) { tile = default; input = 0; why = ""; return true; }
    private static bool AtTile(EntityManager em, Entity e, ObjectID id, int2 tile) => AtTileResult;
    private static Entity FindAt(World world, ObjectID id, int2 tile, bool includeDisabled = false) => FindAtResult;
    private static void RebindForge(World world, Pending p) { }
    private static void RebindSalvage(World world, Pending p, Entity found = default(Entity)) { RebindSalvageCalls++; }
    private static int HeldCount(World world, Entity player, ContainedObjectsBuffer item) => 0;
    private static void ObserveLeftover(World world, Entity player, State s) { }
    private static void ObserveUpgrade(World world, Entity player, Pending p) { }
    private static void ObserveLoss(World world, Entity player, Pending p) { }
    private static string SettleReturn(World world, Entity player, State s, Pending p, out bool got, int runId = 0) { got = false; return ""; }
    private static void ObserveSalvagePut(World world, Entity player, Pending p) { }
    private static void SalvagePutFailed(World world, Entity player, State s, Pending p) { }
    private static MaintenanceMaterialDelta[] ReadMaterialDeltas(World world, Entity player, Pending p) => Array.Empty<MaintenanceMaterialDelta>();
    private static void NoteGearMove(int slot, ContainedObjectsBuffer item, GearSlotChangeKind kind) { }
    private static AIGoal SalvageGoal() => AIGoals.Goal;
    private static bool ResumesIt(World world, Entity player, State s, Pending p, AIGoal g) => ResumesItResult;

    internal static MaintenanceItemFact ItemFactOf(ContainedObjectsBuffer cur)
    {
        if (cur.objectID == ObjectID.None) return MaintenanceItemFact.Empty;
        return new MaintenanceItemFact(
            cur.objectID.ToString(),
            cur.variation,
            cur.amount,
            cur.maxDurability,
            cur.quantity > 0 ? cur.quantity : 1,
            cur.maxDurability > 0 ? cur.role : GearRole.None,
            cur.fillAmount,
            cur.fillMax);
    }

    private static MaintenanceSlotFact SnapshotOf(Pending p, string defaultKind)
    {
        if (p == null) return null;
        var req = p.Request;
        var cur = p.Current;
        return new MaintenanceSlotFact
        {
            Kind = string.IsNullOrEmpty(req?.Mode) ? defaultKind : req.Mode,
            Mode = req?.Mode ?? "",
            Where = req?.Where ?? "",
            SourceSlot = req != null ? req.SourceSlot : -1,
            InputSlot = req != null ? req.InputSlot : -1,
            ItemId = cur.objectID == ObjectID.None ? "" : cur.objectID.ToString(),
            ItemVariation = cur.variation,
            ItemAmount = cur.amount,
            ItemMax = cur.maxDurability,
            ItemQuantity = cur.objectID == ObjectID.None ? 0 : (cur.quantity > 0 ? cur.quantity : 1),
            ItemRole = cur.maxDurability > 0 ? cur.role : GearRole.None,
            ItemFillAmount = cur.fillAmount,
            ItemFillMax = cur.fillMax,
            PutConfirmed = p.PutConfirmed,
            Upgraded = p.Upgraded,
            TakeConfirmed = p.TakeConfirmed,
            Posted = p.Posted,
            Observation = p.Observation ?? "",
            Lost = p.Lost,
            AutoNote = p.AutoNote ?? "",
            RetainRunId = p.RetainRunId,
        };
    }

    public static string CheckGoal(World world, Entity player, ObjectID item, int slot, string mode, string where, int[] slots = null, bool all = false, string from = null) => null;
    public static int[] RemainingRepairSlots() => null;
    public static readonly HashSet<ObjectID> FetchItems = new HashSet<ObjectID>();
    internal static bool IsFetchItem(ObjectID item) => item == ObjectID.ScrapPart || FetchItems.Contains(item);
    private static string Report(World world, Entity player) => "";
    // The slot as the game's durability and mode rules judge it, from AIInventory.TestSlots.
    private static RepairSlotProbe ProbeRepairSlot(World world, Entity player, int slot, string mode)
    {
        if (!AIInventory.Read(world, player, slot, out var x)) return new RepairSlotProbe { ReadFailed = true };
        bool full = x.amount >= AIMaintenanceRules.TargetAmount(mode, x.maxDurability);
        return new RepairSlotProbe { ItemId = x.objectID.ToString(), Variation = x.variation, Eligible = !full, AlreadyFull = full };
    }
    private static List<MaintSlotRank> QueueRanks(World world, Entity player, string mode, out bool readFailed) { readFailed = false; return new List<MaintSlotRank>(); }
    public static string GoalWhere(World world, Entity player, string mode, string where) => where;
    public static void PinSalvage(World world, Entity player, AIGoal g, List<SlotPin> pins = null) { }
    internal static bool Waiting(World world, Entity player) => false;
    public static bool SalvageUnconfirmedResult;
    public static bool SalvageUnconfirmed(World world, Entity player, AIGoal g, out string fact) { fact = SalvageUnconfirmedResult ? "unconfirmed" : null; return SalvageUnconfirmedResult; }
    public static bool GoalDoneResult;
    public static MaintenanceGoalDoneFact GoalDoneFactResult;
    public static Func<World, Entity, bool> GoalDoneHook;
    public static int ConfirmedRepairCountResult;
    public static string PartialDoneSummaryResult = "";
    public static string AlternativeStationNoteResult = "";
    public static int OnGoalSetCalls, OnGoalEndedCalls;
    public static void OnGoalSet(World world, Entity player, AIGoal g, List<SlotPin> pins = null) { OnGoalSetCalls++; }
    public static void OnGoalEnded() { OnGoalEndedCalls++; }
    internal static void CarrySalvageDone(int done) { }
    internal static int UnusedSalvageDone() => 0;
    public static string PartialDoneSummary() => PartialDoneSummaryResult;
    public static string AlternativeStationNote(World world, Entity player, string mode, string excludeWhere) => AlternativeStationNoteResult;
    public static bool ConfirmSalvageDoneResult = true;
    private static bool ConfirmSalvage(World world, Entity player, Pending p, out MaintenanceResultFact outcome, out bool read, out bool gone, out bool exact)
    {
        read = true; gone = ConfirmSalvageDoneResult; exact = !ConfirmSalvageDoneResult;
        outcome = MaintenanceResultFact.SalvageOutcome(ConfirmSalvageDoneResult, false, p.Request?.InputSlot ?? 0, read, gone, exact,
            ItemFactOf(p.Current), 0, ConfirmSalvageDoneResult ? 2 : 0, 2, Array.Empty<MaintenanceSalvagePartDelta>(), "");
        return ConfirmSalvageDoneResult;
    }
    internal static void SeedRepairForTest(World w, Entity p, Pending repair)
    {
        var s = Sync(w, p);
        s.Repair = repair;
    }
    internal static void SeedSalvageEndedForTest(World w, Entity p, AIGoal endedGoal, int stage = 0)
    {
        var s = Sync(w, p);
        s.SalvageEnded = endedGoal != null ? new SalvageEnd { Goal = endedGoal, Stage = stage } : null;
    }
    internal static void RunObservePendingForTest(World w, Entity p) => ObservePending(w, p, Sync(w, p));
    internal static bool RunConfirmRepairForTest(World w, Entity p, Pending pending, out MaintenanceResultFact outcome)
        => ConfirmRepair(w, p, pending.Request, new PendingHandle(pending), out outcome);
    internal static void SeedRepairGoalForTest(World w, Entity p, int goalRev)
    {
        var s = Sync(w, p);
        s.RepairGoal = new GoalRepairState { GoalRev = goalRev };
    }
    internal static void RunRecordRepairConfirmedForTest(World w, Entity p, Pending pending, bool repaired)
        => RecordRepairConfirmed(Sync(w, p), pending, repaired);
    internal static void SeedSalvageGoalForTest(World w, Entity p, GoalSalvageState sg)
    {
        var s = Sync(w, p);
        s.SalvageGoal = sg;
    }
    internal static int SalvageEndedStageForTest(World w, Entity p)
    {
        var s = Sync(w, p);
        return s.SalvageEnded == null ? -1 : s.SalvageEnded.Stage;
    }
    internal static string SalvageEndedFactForTest(World w, Entity p)
    {
        var s = Sync(w, p);
        return s.SalvageEnded?.Fact ?? "";
    }
    internal static bool RunSettleSalvageForTest(World w, Entity p, Pending pending, AIGoal endedGoal, out string fact, int runId = 0)
    {
        var s = Sync(w, p);
        s.Salvage = pending;
        s.SalvageEnded = endedGoal != null ? new SalvageEnd { Goal = endedGoal, Stage = 0 } : null;
        return SettleSalvage(w, p, s, pending, out fact, runId);
    }
    public static bool GoalDone(World world, Entity player, out MaintenanceGoalDoneFact fact)
    {
        bool ok = GoalDoneHook != null ? GoalDoneHook(world, player) : GoalDoneResult;
        fact = GoalDoneFactResult ?? (ok ? new MaintenanceGoalDoneFact(MaintenanceDoneKind.ExplicitRequestDone) : MaintenanceGoalDoneFact.Empty);
        return ok;
    }
    public static int ConfirmedRepairCount() => ConfirmedRepairCountResult;
    // Stage 8a settlement hook (Peek/CommitOptionsSig)
    public static string PendingOptionsSig;
    public static readonly List<(string member, string sig)> CommittedSigs = new List<(string, string)>();
    public static string PeekOptionsSigForTest() => PendingOptionsSig;
    public static void CommitOptionsSig(string memberName, string sig) { CommittedSigs.Add((memberName ?? "", sig ?? "")); }
    public static void SeedResultForTest(string text, int goalRev)
    {
        var s = Sync(Harness.World, Harness.Player);
        WriteResult(s, MaintenanceResultKind.Outcome, text, goalRev, null, 0, MaintenanceSlotKind.None);
    }
    internal static void SeedPendingForTest(World w, Entity p, Pending pending)
    {
        var s = Sync(w, p);
        s.Pending = pending;
    }
    internal static void SeedSalvageForTest(World w, Entity p, Pending salvage)
    {
        var s = Sync(w, p);
        s.Salvage = salvage;
    }
    public static bool HasPendingForTest => States.TryGetValue(AIAgent.Cur, out var s) && s.Pending != null;
    public static bool HasRepairForTest => States.TryGetValue(AIAgent.Cur, out var s) && s.Repair != null;
    public static bool HasSalvageForTest => States.TryGetValue(AIAgent.Cur, out var s) && s.Salvage != null;
    public static MaintenanceResultFact LastResultFactForTest => States.TryGetValue(AIAgent.Cur, out var s) ? s.LastResultFact : null;
    public static int LastResultRevForTest => States.TryGetValue(AIAgent.Cur, out var s) ? s.LastResultRev : -1;
    public static string ActivePinnedWhere() => "";
    public static ReportGearFacts GatherMaintenanceForTest()
    {
        var goal = AIGoals.Goal;
        bool runs = goal != null && goal.IsReal;
        bool cost = AIMaintenanceRules.CostGoal(runs && goal.kind == GoalKind.Maintenance, goal?.mode);
        int rev = States.TryGetValue(AIAgent.Cur, out var s) ? s.LastResultRev : -1;
        int use = AIMaintenanceRules.LastResultUse(rev, AIGoals.GoalRevision, runs, cost, false);
        var maint = ReadMaintenanceState(use, null, out var shortage);
        return new ReportGearFacts { Maintenance = maint, Shortage = shortage };
    }
    public static void ResetForTest()
    {
        States.Clear();
        AIBaseStockReader.Reset();
        ObservePendingHook = null; StaleHook = null; SameOriginalGoalResult = false;
        QueueReadyResult = null; AtTileResult = false; FindAtResult = Entity.Null;
        RebindSalvageCalls = 0; ResumesItResult = false;
        PendingOptionsSig = null; CommittedSigs.Clear();
        SalvageUnconfirmedResult = false; GoalDoneResult = false; GoalDoneFactResult = null;
        FetchItems.Clear(); GoalDoneHook = null; ConfirmedRepairCountResult = 0; PartialDoneSummaryResult = ""; AlternativeStationNoteResult = ""; ConfirmSalvageDoneResult = true; OnGoalSetCalls = 0; OnGoalEndedCalls = 0;
    }
}
public static class AIFirstRepair   // backed by real Core/AIFirstRepairRules.FirstRepairState (stage 8a H9)
{
    public static readonly FirstRepairState State = new FirstRepairState();
    public static bool CarryNextReport;
    public static void GoalEnding(AIGoal g, GoalEnd e) { }
    public static void Answered() => State.Answered(AIAgent.Cur?.Id ?? "");
    public static void Lost(string memberId, int reportId) => State.Lost(memberId, reportId);
    public static bool ReportGatherForTest(string memberId, int reportId, float now)
    {
        bool carried = CarryNextReport;
        if (carried) State.Sent(memberId, reportId, now, true);
        return carried;
    }
    public static void ResetForTest() { State.Clear(); CarryNextReport = false; }
}
public static partial class AIBasePlan   // stage 8a farm fix notes 2-queue boundary (Take / Settled)
{
    private static readonly Dictionary<string, List<string>> _pending = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<string>> _inFlight = new Dictionary<string, List<string>>(StringComparer.Ordinal);
    public static readonly List<(string member, bool taken)> SettledLog = new List<(string, bool)>();
    public static void AddFarmFixNoteForTest(string meId, string note)
    {
        if (!_pending.TryGetValue(meId, out var list)) _pending[meId] = list = new List<string>();
        list.Add(note);
    }
    public static List<string> FarmFixNotesTake(string meId)
    {
        meId = meId ?? "";
        if (_inFlight.TryGetValue(meId, out var prev) && prev.Count > 0) FarmFixNotesSettled(meId, false);
        if (!_pending.TryGetValue(meId, out var p) || p.Count == 0) return new List<string>();
        var taken = new List<string>(p);
        p.Clear();
        _inFlight[meId] = taken;
        return new List<string>(taken);
    }
    public static void FarmFixNotesSettled(string meId, bool taken)
    {
        meId = meId ?? "";
        SettledLog.Add((meId, taken));
        if (!_inFlight.TryGetValue(meId, out var fl) || fl.Count == 0) return;
        if (!taken)
        {
            if (!_pending.TryGetValue(meId, out var p)) _pending[meId] = p = new List<string>();
            p.InsertRange(0, fl);
        }
        fl.Clear();
    }
    public static List<string> PendingNotesForTest(string meId) => _pending.TryGetValue(meId ?? "", out var p) ? new List<string>(p) : new List<string>();
    public sealed class FarmPlanNow
    {
        public string BaseId = "";
        public long RecUnix;
        public BasePlanFarm Farm;
        public readonly List<(int x, int y, string seed)> Tiles = new List<(int x, int y, string seed)>();
        public readonly List<(int x1, int y1, int x2, int y2)> Zones = new List<(int x1, int y1, int x2, int y2)>();
    }
    public static FarmPlanNow FarmPlanAtResult;
    public static BasePlanFarm MainFarmPlanResult;
    public static bool FarmPlanExistsOrPendingResult;
    public static AIBasePlanSet TestPlanSet = new AIBasePlanSet();
    public static int TestApplyPlanPrefCalls;
    public static FarmPlanNow FarmPlanAt(World server, Entity player, int2 meTile) => FarmPlanAtResult;
    internal static BasePlanFarm MainFarmPlan() => MainFarmPlanResult ?? FarmPlanAtResult?.Farm;
    internal static bool FarmPlanExistsOrPending() => FarmPlanExistsOrPendingResult;
    public static bool ApplyMemberPlanPref(World server, PlanPrefInput input, out PlanPrefApplyResult result, out string redesignNote, out bool redesignTried, out string blockWhy)
    {
        TestApplyPlanPrefCalls++;
        redesignNote = "";
        redesignTried = false;
        blockWhy = null;
        var mb = AIBase.WorldBase();
        int x = mb.set ? mb.x : 0, y = mb.set ? mb.y : 0;
        AIBasePlanPrefs.SyncPrefBase(TestPlanSet, x, y, out _, out _);
        result = AIBasePlanPrefs.Apply(TestPlanSet, input, x, y);
        return true;
    }
    public static void ResetForTest()
    {
        _pending.Clear();
        _inFlight.Clear();
        SettledLog.Clear();
        FarmPlanAtResult = null;
        MainFarmPlanResult = null;
        FarmPlanExistsOrPendingResult = false;
        TestPlanSet = new AIBasePlanSet();
        TestApplyPlanPrefCalls = 0;
    }
}
public static class SmeltBoard { public static void Remove(string name) { } }
public static class AIGoalCountSources   // the goal count's sources: the bag the tests fill (AIBody.Bag); no chests, no craft chests
{
    public static AIGoalCount.HaveResult Have(World server, Entity player, ObjectID id, Entity station = default, bool material = true)
    { int n = AIBody.Bag.TryGetValue(id, out int b) ? b : 0; return new AIGoalCount.HaveResult { Total = n, Bag = n, Material = n }; }
    public static int Total(World server, Entity player, ObjectID id) => Have(server, player, id, default, false).Total;
    public static bool CurrentForTest;   // true: the current member is Harness.World / Harness.Player
    public static bool Current(out World server, out Entity player) { server = CurrentForTest ? Harness.World : null; player = CurrentForTest ? Harness.Player : default; return CurrentForTest; }
}
public static class AIBaseWidenRun { internal static void UpperAnswered() { } }   // base widening
public struct TileCD { }
public sealed class AITileReader   // the tile reader (core-tests tileread)
{
    public static Func<int2, bool> WalkableHook;
    public AITileReader(World server) { }
    public bool Ok => true;
    public bool HasWall(int2 p, out TileCD wall, out bool hasOre, out int oreTileset) { wall = default; hasOre = false; oreTileset = 0; return false; }
    public bool Walkable(int2 p) => WalkableHook == null || WalkableHook(p);
}
public struct ContainedObjectsBuffer
{
    public ObjectID objectID;
    public int variation;
    public int amount;
    public int maxDurability;
    public GearRole role;
    public int quantity;
    public int fillAmount;
    public int fillMax;
    public bool EqualsExact(ContainedObjectsBuffer o) => objectID == o.objectID && variation == o.variation && amount == o.amount;
}   // a bag slot
public static partial class AIBody { public static bool TestCommandsOn => false; }   // the test command switch file
public static partial class AIPlanner { internal static void HostHeldRelease(string why) { } }   // bag tidy: the host's stop
public static partial class AIBrain   // gathermore, gather hand, the craft script's idle work
{
    internal static bool GatherMoreHold(World server, Entity player, float now, ref string detail) => false;
    internal static void GatherMoreEnded(List<AIGoalCount.EndedRow> ended, AIGoal g, string end) { }
    internal static string GatherMoreObserved(World server, Entity player, string observed, string what) => observed;
    internal static HashSet<string> GatherHandOffOres(World server, List<AICandidate> list, Func<AICandidate, bool> movable, float px, float pz) => new HashSet<string>();
}
// body.stock is rendered from ReportStockFacts (Core/AIReportStock.BridgeJson v2); keep empty offline placeholder
public static partial class AIChestStock { public static string BridgeJson() => AIReportStock.BridgeJson(null); internal static HashSet<int2> VisibleChestTiles(World world, Entity player) => new HashSet<int2>(); }
public sealed class HoeFloorRequest
{
    public List<int2> Targets;
    public ObjectID FilterItem;
    public Func<int2, bool> InArea;
    public bool SafeStandOnly;
    public Func<(int x, int y, int r)[]> AvoidFledZones;
    public bool WaitPull;
    public Func<int> LiveMaxGain;
    public string Key;
    public Action<int2, List<int2>, string> OnPress;
}
public sealed class HoeFloorSkill : StubWorkSkill
{
    public HoeFloorSkill(HoeFloorRequest req = null) { Name = "자연 바닥 청소"; if (req != null) Key = req.Key; }
}
public static class AIHoeFloor
{
    internal static bool IsUnsafeStandFloor(AITileReader tr, int2 tile, List<TileCD> layers) => false;
    internal static bool MapReady(object map) => true;
    internal static object ReadTileMap(World server) => null;
    internal static bool TryNaturalFloorAt(World server, AITileReader tr, object map, int2 tile,
        out int type, out int tileset, out ObjectID itemId, out bool immune)
    {
        type = tileset = 0; itemId = ObjectID.None; immune = false;
        return false;
    }
    public static bool HasWorkingHoeValue = true;
    public static bool HasWorkingHoe(World server, Entity player) => HasWorkingHoeValue;
    public static bool IsNaturalFloorItem(World server, ObjectID itemId) => false;
}
public static class AIClearFloor
{
    public static string NoChoiceWhy = "";
    public static bool HoeMissing;
    public static List<string> HoeMissingRelated = new List<string>();
    public static bool ZeroTargets;
    public static int DoneCount() => 0;
    public static void OnGoalSet(World server, Entity player, AIGoal g, PlaceRef pr) { }
    public static void FinalizeBeforeBlock(string why) { }
    public static void NoteApproachBlocked(AIGoal g, int2 target, string why) { }
    public static bool AreaVerdictFor(AIGoal g, ref StepEndIn x) => false;
}
