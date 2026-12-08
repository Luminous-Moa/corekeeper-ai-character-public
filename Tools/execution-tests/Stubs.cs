// Game, network and physical body boundaries only. AIGoals, Apply, AISkill and host-order rules are production code.
using System;
using Unity.Mathematics;
using System.Collections.Generic;
using Unity.Entities;

namespace Pug.UnityExtensions { public sealed class Unused { } }
namespace PugTilemap { public sealed class Unused { } }
namespace Unity.Collections { public sealed class Unused { } }
namespace Unity.Physics { public sealed class Unused { } }
namespace Unity.Transforms { public struct LocalTransform { public Unity.Mathematics.float3 Position; } }
namespace UnityEngine { public static class Time { public static float realtimeSinceStartup; public static int frameCount; } }   // frameCount: the frame profiler's frame alignment (6-끊김수정.md)
namespace Unity.Entities
{
    public struct Entity
    {
        public int Index;
        public static Entity Null => default;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index;
        public static bool operator !=(Entity a, Entity b) => a.Index != b.Index;
        public override bool Equals(object other) => other is Entity e && this == e;
        public override int GetHashCode() => Index;
    }
    public sealed class EntityManager
    {
        public bool Exists(Entity entity) => true;
        public bool HasComponent<T>(Entity entity) => false;
        public T GetComponentData<T>(Entity entity) => default;
    }
    public sealed class World { public EntityManager EntityManager = new EntityManager(); }
}

public enum ObjectID { None, WallDirtBlock, CopperOre, TinOre, Wood, CopperBreastArmor, YellowFirefly }
// EdgeCandidateRole comes from the linked Core/AICandidateAssembler.cs (D5: AIBrain.OnSkillEnded records failures through it)
// Life producers are exercised by the module adapters (life-craft-tests, life-cook-tests). This regression owns explicit controls.
public static class AIFarm { public sealed class Selection { } internal static bool AreaVerdictFor(AIGoal g, ref StepEndIn x) => false; }   // AIGoals.EndGoal: a range farm step's verdict (core-tests SRES runs its rule)
public static class AIFarmRoots { public static void Ended(AISkill skill) { } }   // AIBrain.OnSkillEnded: the farm goal's root cut (core-tests FARMROOT runs its rule)
public static class AIFarmSeedFetch { public static void Ended(AISkill skill) { } }   // AIBrain.OnSkillEnded: the farm goal's seed take / walk failures (core-tests FARMROOT runs its rule)
public static class AIActLog { public static void SkillEnded(AISkill skill) { } }   // AIBrain.OnSkillEnded: the interaction record's held failures (core-tests ACTLOG runs its rules)
public static class AIWayLayer
{
    internal static WalkEnd Ended(AISkill s, float now, (int x, int y)? offered) { var e = new WalkEnd { RunKey = s.Key ?? "", Reason = s.Reason ?? "", End = s.End, Stop = s.Stop, Time = now }; s.EndValue = e; return e; }   // AIBrain.OnSkillEnded: the end as one value (the game side fills the member, the tile and the log line)
    // AIExpedition: the member's failure memory on the real Core (the member: AIAgent.Cur — a new one after Harness.Reset; the body
    // AIBody.PosValue, the clock Time.realtimeSinceStartup, the dig power AIBrain.PlanDamage)
    internal static class Memory
    {
        static AIAgent _who; static AIWayMemory _mem;
        internal static AIWayMemory Of() { if (!ReferenceEquals(_who, AIAgent.Cur)) { _who = AIAgent.Cur; _mem = new AIWayMemory(); } return _mem; }
        sealed class Knows : IWayNow
        {
            public float Now => UnityEngine.Time.realtimeSinceStartup; public long Unix => 1000000 + (long)Now;
            public (int x, int y) Body => ((int)Math.Round(AIBody.PosValue.x), (int)Math.Round(AIBody.PosValue.z)); public int Room => 0;
            public bool InRange(int x, int y) => Math.Max(Math.Abs(x - Body.x), Math.Abs(y - Body.y)) <= AIWindowLeg.Radius;
            public byte MapCell(int x, int y) => WayRing.Unseen; public byte MapWhy(int x, int y) => AIMapWhy.Unknown;
            public int Tool => AIBrain.PlanDamage;
            public long Layer(int x, int y) => 0; public int GroundAt(int x, int y) => -1; public byte TileState(int x, int y) => 255;
        }
        static IWayNow NowHere() => new Knows();
        internal static void NotePlanNone(int2 t, string why, string key, bool fromBody) => Of().NotePlanNone(NowHere(), t.x, t.y, why, key, null, fromBody, 0);
        internal static void Planned(int2 t, WayPlanSays says, string why, string key) => Of().Planned(NowHere(), t.x, t.y, says, why, key, 0);
        internal static bool PlanNoneOut(int2 t, bool alsoTrip) => Of().PlanNoneOut(NowHere(), t.x, t.y, alsoTrip, out _);
        internal static HashSet<(int x, int y)> PlanNoneTiles(bool alsoTrip) => Of().PlanNoneTiles(NowHere(), alsoTrip);
        internal static WayFail PlanNoneFact(int2 t, bool alsoTrip) => Of().PlanNoneFact(NowHere(), t.x, t.y, alsoTrip);
        internal static float ReleaseIn(WayFail r) => r == null ? float.PositiveInfinity : Of().ReleaseIn(r, UnityEngine.Time.realtimeSinceStartup);
        internal static bool PlanNoneToolRecheck(int2 t) => Of().PlanNoneToolRecheck(NowHere(), t.x, t.y);
        // the tests note a far walk's stop as TunnelSkill does
        internal static void NoteTripStop(int2 target, (int x, int y) stopAt) => Of().NoteTripStop(NowHere(), (target.x, target.y), stopAt, stopAt, 10, "구간 이동 멈춤", "dig:" + target.x + "," + target.y);
        internal static AIWayMemory Mem => Of();
        internal static IWayNow Here() => NowHere();
    }
    // the goal chest's direct errand asked as named (the game side's AIWayLayer.Choices.NamedNote, on the real Core)
    internal static class Choices
    {
        internal static string NamedNote(string kind, string key)
        {
            var mem = Memory.Mem; var me = Memory.Here();
            var a = new WayChoiceAsk { Kind = kind, Key = key };
            if (WayNotes.ErrandChestTile(key, out int x, out int y)) { a.HasTile = true; a.X = x; a.Y = y; }
            var v = mem.AskChoice(WayChooser.Named, a, me);
            return v.Rec == null ? "" : mem.ChoiceNote(v.Rec, WayChooser.Named, me.Unix);
        }
    }
    internal static class Facts
    {
        internal struct ResumeSnap { public ResumeTarget Target; public WayValue? Way; public float CapturedAt; }
        static AIAgent _who; static bool _has; static ResumeSnap _snap;
        static void SyncWho() { if (!ReferenceEquals(_who, AIAgent.Cur)) { _who = AIAgent.Cur; _has = false; _snap = default; } }
        internal static WayValue? WayTo(World server, Entity player, AICandidate target, float now) => null;
        internal static void StoreResume(World server, Entity player, ResumeTarget target, WayValue? way, float now)
        { SyncWho(); _snap = new ResumeSnap { Target = target, Way = way, CapturedAt = now }; _has = true; }
        internal static void RefreshResume(World server, Entity player, ResumeTarget target, AICandidate suspended, float now)
        { SyncWho(); _snap = new ResumeSnap { Target = target, Way = WayTo(server, player, suspended, now), CapturedAt = now }; _has = true; }
        internal static bool ReadResume(out ResumeSnap snap) { SyncWho(); snap = _snap; return _has; }
        internal static void ClearResume() { SyncWho(); _has = false; _snap = default; }
    }
}
public static class AICook { public sealed class Selection { } }
public static class AISmelt
{
    public sealed class Selection { } public static void OnGoalSet(Unity.Entities.World w, Unity.Entities.Entity p, AIGoal g) { }   // 2026-11-08 자동 가공 boundary (life-smelt-tests runs the real one)
    public static string Unused;   // 재실기 N7: what the finished smelt step took that no later step uses (life-smelt-tests checks the real one)
    public static string UnusedAfterStep(string source, string goalText) { string u = Unused; Unused = null; return u; }
    public static int PutUnits, ReceivedUnits;
    internal static void StepProgress(out int putUnits, out int received) { putUnits = PutUnits; received = ReceivedUnits; }
    internal static void StepProgressReadOnly(out int putUnits, out int received) { putUnits = PutUnits; received = ReceivedUnits; }
}
public sealed class AICraftSelection { }
public sealed class MaintenanceRequest { }
public static class AICraft
{
    public static int MainCount(World world, Entity player, ObjectID item) => AIBody.Bag.TryGetValue(item, out int n) ? n : 0;
}
public static class AILife
{
    public static readonly LifeCursor Cursor = new LifeCursor("test", 0);
    public static bool BlocksInventoryView(World world, Entity player) => Cursor.Open;
    public static void LeaveNavigation() { Cursor.Reset("test", 0); }
    public static string Navigate(LifeNav nav) => null;
    public static string Stale(World world, Entity player, AICandidate candidate) => null;
    public static void Starting(AICandidate candidate, AISkill skill) { }
    public static void Ended(AISkill skill) { }
    public static void OnGoalChanged() { }
    public static string Report() => "";
    public static List<string> TakeStallReports() => new List<string>();
    public static void UpperAnswered() { }
    public static void BodyAction() { }
}
public struct HealthCD { public int health; }
public static class AISlot { public const int Goals = 15, Expedition = 19; }
public sealed class AIAgent
{
    public string Name = "Gemini";
    public string Id = "gemini";
    public readonly object[] Slots = new object[21];
    public static AIAgent Cur = new AIAgent();
    private readonly Dictionary<int, object> _state = new Dictionary<int, object>();
    public T Get<T>(int slot) where T : class, new()
    {
        object state = Slots[slot];
        if (state == null) Slots[slot] = state = new T();
        return (T)state;
    }
}
public static class AIPlayerSpikeMod
{
    public static string WorldId = "test";
    public static void Log(string message) => Harness.Trace.Add(message);
    public static void Reply(string message, ChatKind kind = ChatKind.Status, string repeatKey = null) => Harness.Trace.Add(message);
    public static void LogError(string message, Exception error) => Harness.Trace.Add(message + " " + error.Message);
}
public static class AIPlaceGoal
{
    public static string CheckGoto(World w, Entity p, string where) => null;
    public static string CheckPlace(World w, Entity p, string item, int n, string where) => null;
    public static void OnGoalSet(World w, Entity p, AIGoal goal, PlaceRef r) { }
    public static string NoChoiceText(GoalKind kind) => "";
    public static void LogChanged(string key, string msg) => AIPlayerSpikeMod.Log(msg);
}
public static class AIGoalFeatures
{
    public static bool Done;
    public static bool TryDone(World w, Entity p, GoalKind kind, out string done)
    {
        if (AIInventory.OwnsGoal(AIGoals.Goal)) return AIInventory.GoalDone(w, p, out done);
        done = Done ? "arrived" : "";
        return Done;
    }
    public static string StallNote(World w, Entity p, GoalKind kind) => "no accessible facility";
    public static string Guidance = "";
    public static string CompletionGuidance(World w, Entity p, AIGoal goal) => AIInventory.OwnsGoal(goal) ? Guidance : "";
}
public static class AIExperience
{
    public static void GoalEnding(AIGoal goal, GoalEnd end) => Harness.Trace.Add("experience end " + end.Outcome);
    public static void GoalStarting(World w, Entity p, AIGoal oldGoal, AIGoal newGoal) { }
    public static void StepNotStarted(World w, Entity p, PlanStep st, StepResult r) => Harness.Trace.Add("experience not started " + r.Outcome);
    public static void PlanResult(string result, int report, string trigger, string decision, string goal, string why, string say, string reason, float secs, string recall = null, IList<string> about = null) => Harness.Trace.Add($"plan result {result} {decision}");   // 재실기 N6: AIPlanner.ApplyHold
}
// Inventory engine/Unity is tested in its separate adapter. This boundary supplies observed receipts to real AIGoals.
public sealed class AIInventoryMove { }
public static class AIInventory
{
    public static bool ChestOpen;   // 3차 실기 검수 (DropOwedCall closes an open chest)
    internal static void CloseChest() { ChestOpen = false; }
    public static bool Observed;
    public static bool OwnsGoal(AIGoal goal) => goal != null && (AIGoalKinds.IsInventory(goal.kind)
        || goal.kind == GoalKind.Store && (goal.item != ObjectID.None || goal.count > 0 || goal.keep >= 0 || goal.slot >= 0 || !string.IsNullOrEmpty(goal.where)));
    public static void GoalSet(World world, Entity player, AIGoal goal) { Observed = false; }
    public static bool GoalDone(World world, Entity player, out string note) { note = Observed ? "actual inventory receipt" : ""; return Observed; }
    public static string StallNote(World world, Entity player) => "no current inventory choice";
    public static string CheckGoal(World world, Entity player, GoalKind kind, ObjectID item, int count, string where, int keep, int slot) => null;
    internal static bool Read(World world, Entity entity, int slot, out ContainedObjectsBuffer value) { value = default; return false; }
    public static Func<AIGoal, int> MovedForGoalFn;
    public static int MovedForGoal(AIGoal goal) => MovedForGoalFn != null ? MovedForGoalFn(goal) : 0;
    internal static bool Delivered(AIGoal g) => false;   // the give step (salvage) has its own tests
    public static bool ChestIsOpen => ChestOpen;
}
public static partial class AIBody
{
    public static float3 PosValue;   // 3차 실기 검수: the body position the tests move
    public static float3 Pos(World world, Entity player) => PosValue;
    public static int2 TileOf(float3 pos) => new int2((int)pos.x, (int)pos.z);
    public static AISkill Current;
    public static int Stops;
    public static bool TailRunning => S.tailOn && Current != null && Current.Status == SkillStatus.Running;
    private sealed class BodyState
    {
        public bool tailOn;
        public SkillStatus tailStatus;
        public string tailReason = "";
        public SkillEnd tailEnd;
    }
    private static BodyState S = new BodyState();
    public static Dictionary<ObjectID, int> Bag = new Dictionary<ObjectID, int>();
    public static Dictionary<int, ObjectID> SlotObjects = new Dictionary<int, ObjectID>();
    public static ObjectID SlotItem(World world, Entity player, int slot, out bool broken) { broken = false; return SlotObjects.TryGetValue(slot, out var item) ? item : ObjectID.None; }
    public static Dictionary<ObjectID, int> InventoryCounts(World w, Entity p) => new Dictionary<ObjectID, int>(Bag);
    private static bool IsDown(World w, Entity p) => false;
    private static void DropPress(string why, float now) { }
    public static void ResetTail() => S = new BodyState();
    public static void BeginTail()
    {
        S.tailOn = true; S.tailStatus = SkillStatus.Done;
        S.tailReason = "selected mining complete"; S.tailEnd = SkillEnd.None;
    }
    public static void StartSkill(World w, Entity p, AISkill skill, float now)
    {
        if (Current != null) Stop(w, p, now, "new chosen action");
        Current = skill; skill.StartTime = now; skill.Start(w, p, now);
    }
}
public static partial class AIPlanner
{
    public sealed class State {
        internal IEnumerable<string> PendingEvents => _events.AsReadOnly();
        public AIPlanQueue Plan = new AIPlanQueue(); public AIHostOrders Orders => AIPlanner.Orders;
        public bool _planNext, HeldWatch; public string _reqPlanSource, _planEndedSource, _owedPlanTrigger, _down;
        public float _pausedAt; public int _pauseReport;   // 재실기 N7 (real AIPlanner.State has these)
        public string CompletionConflictScope;
        public readonly HashSet<string> ReportedCompletionConflicts = new HashSet<string>();
        public PlanInbox Inbox = new PlanInbox(); public float _lastPlanAt; public int _reqChatSeenBefore, _chatSeen, _reqOrderSeq, HostOrderSeq;
        public AIGoal _reqGoal, _pendingStop; public int _pendingStopReport;   // review 막음-1 / 고칠 것-4 (real AIPlanner.State has these)
        public bool _ansTaken, _thinkTold, _ansOwedHandled, _inAnswer;   // answer lifecycle and synchronous report guard
        public string _ansEnded, _ansOwed;
        public StepResult Last; public string LastEventLine, DownGoal; public StepResult LastEventOf;   // 막힘 결과 (real AIPlanner.State has these)
        public readonly K3State K3 = new K3State();
        public (string text, int n, string ground) HoldLine; public string HeldK3Source; public readonly HashSet<PlanStep> _c5Used = new HashSet<PlanStep>();   // the held plan (real AIPlanner.State has these)   // 제작 K3 (Settle asks K3Flow.Asks; the feature is off here)
        // the real State's fields the extracted planner members use (feature state stays at its default here)
        internal readonly FailureReportBuffer Failures = new FailureReportBuffer();
        public readonly IdleWorkState Idle = new IdleWorkState();
        public readonly SmeltOverlapState SmeltOv = new SmeltOverlapState();
        public string PlanTrigger; public List<string> _ansAbout, _orderAbout; public bool _shareWalkDirty;
        public bool _reqHeld; public long _reqNeed, _reqHeldAt, _reqSentNeed; public string _reqSentLine, _reqSentBody;
        public List<string> _reqSentEvents; public int _reqChestHostGen, _reqChatSeenNext; public string _reqDownGoal;
        public bool ChestHostEvent; public int _chestHostGen;
    }
    public static State Cur = new State();
    public static AIHostOrders Orders = new AIHostOrders();
    public static int EndReports, Replans;
    public static bool IsWatching = true;   // 3차 실기 검수 (the list stall report goes only while the planner watches)
    public static void Enable(World w, Entity p) { }
    public static void Disable(string why, World server = null, Entity player = default) { }
    public static void OnHostGoal(World w, Entity p, string text) { }
    public static void RecordFailure(string skill, string key, string reason, string goal, float now, IFailureFacts facts = null) => Cur.Failures.Add(skill, key, reason, goal, now, facts);   // as AIPlanner.Failures.cs
}
// 실기 D9 (29be7435): AIGoals checks and sets the recover_grave goal through AIGrave; grave tracking is game state.
public static class AIGrave
{
    public static string CheckGoal(World w, Entity p, string where, bool fromHost = false) => null;
    public static void OnGoalSet(World w, Entity p, AIGoal g) { }
}
public sealed class AIAction { public Func<World, Entity, AICandidate, string> Stale; }
public static partial class AIActions
{
    public static AISkill Make(AICandidate c) => c.kind == "mine" || c.kind == "gather_group" || c.kind == "explore" || c.kind == "retreat" ? new ProbeSkill(c.key) : null;
    private static AIAction Of(AICandidate candidate) => null;
}
public static class AIVitals
{
    public static int Downs; public static void NoteChoice(string why) { }
    public static bool DownLossPending => false;   // the loss after a down (its own tests)
    public static string RecoverBlockedWhere() => null;
}
// The menu module has separate actual-source tree tests. This boundary lets the real Loop.Apply and public
// request surface be tested for body-neutral navigation and pending-choice ownership.
public sealed class AIInventoryMenuChoice { public bool IsLeaf; public string action; }
public static class AIInventoryMenu
{
    public static bool Active;
    public static int NavigationCount, LeafCount;
    public static List<AICandidate> Choices = new List<AICandidate>();
    public static string Stale(World w, Entity p, AICandidate c) => c.inventoryMenu == null ? "menu token missing" : null;
    public static bool ApplyNavigation(World w, Entity p, AICandidate c, out string note)
    { note = c.inventoryMenu.action; Active = note != "cancel"; NavigationCount++; return true; }
    public static void NoteLeafSelected(AICandidate c) { LeafCount++; Active = false; }
    public static List<AICandidate> Candidates(World w, Entity p, AIObservation o, string key) => new List<AICandidate>(Choices);
    public static void Reset(string reason = "") { Active = false; NavigationCount = LeafCount = 0; Choices.Clear(); LastReset = reason; GoalChestDirect = c => false; }
    public static string LastReset = "";
    public static List<string> TakeStallReports() => new List<string>();
    public static void UpperAnswered() { }
    public static void BodyAction() { }
    public static Func<AICandidate, bool> GoalChestDirect = c => false;   // the goal chest errand (inventory-menu-tests; ChoiceMemoryTests sets it)
    public static bool IsGoalChestDirect(AICandidate c) => GoalChestDirect(c);
}
public sealed class SeenEnemy { public Entity entity; public float dist; }
public sealed class AIObservation { public float3 pos; public List<SeenEnemy> enemies = new List<SeenEnemy>(); }
public static class AIVision { public static bool CanSee(float3 pos, float2 tile) => Math.Abs(tile.x) <= 10 && Math.Abs(tile.y) <= 10; }
public sealed class AIGatherSelection { }
public static class AIGathering
{
    public static string LimitBlock;
    public static string LimitReason(World w, Entity p, AICandidate c) => LimitBlock;
    public static string LimitNote(World w, Entity p) => "";
    // N13 boundary: the objects break targets name (Tools/gather-tests checks the real ObservedItem over its ECS stubs)
    public static readonly Dictionary<int, ObjectID> BreakObjects = new Dictionary<int, ObjectID>();
    public static ObjectID ObservedItem(World w, AICandidate c)
        => c.itemId != ObjectID.None ? c.itemId : c.kind == "break" && BreakObjects.TryGetValue(c.entity.Index, out var id) ? id : c.itemId;
}
public static class AITravel
{
    public static bool TryApplyTurn(World w, Entity p, AICandidate c, out string why) { why = null; return true; }
}
public static class AIEdge
{
    public static int TailAborts, TailStartCalls;
    public static bool TailContinues(string key) => false;
    public static bool TailStart(World w, Entity p, AISkill skill, bool down) { TailStartCalls++; return false; }
    public static void TailAbort() => TailAborts++;
    public static bool LastAssessedCannotCome(Entity e) => false;
}
public static class AIChargeWatch { public static void NotePick(Entity p, int req, string key, string pred, float now) { } }
// scene replay S0b: the scene events the extracted code sends (the real ones: AIBrain.Window.cs, Core/AIScene.cs)
// scene replay S0w: an action names the choice's scene (the real one: AISceneLog.cs)
public static class AISceneLog { public static int SkillRefs; public static void NoteSkillFrom(AISkill s, AICandidate c) { SkillRefs++; } }
public static partial class AIBrain
{
    public static int SceneEvents;
    static void SceneEvent(string kind, params System.Collections.Generic.KeyValuePair<string, object>[] f) { SceneEvents++; }
    public static bool _treeStepNext, _issuePending;
    public static string _blockNote = "";   // 3차 실기 D (real: AIBrain.Loop.cs property)
    public static string BlockNoteNow => _blockNote;
    public static int PlanDamage;   // 3차 실기 검수: the real AIBrain.PlanDamageNow reads the planned mining damage
    public static int PlanDamageNow => PlanDamage;
    public static void MarkIssue(string t) { if (AIRunGate.IsIdleIssue(t)) _issuePending = true; }
    public static void ResetIdleEngagement() { _issuePending = false; }
}
public static partial class AIBrain
{
    public static int Revision, Calls;
    public static bool Verbose, _sd, _needCall;
    public static string _needReason;
    public static int _hpAtLastCall;
    public static AIGoal Goal => AIGoals.Goal;
    public static readonly List<string> Observations = new List<string>();
    private static AICandidate _queued;
    private static AICandidate _held { get => S._held; set => S._held = value; }
    private static int HeldDropped { get => S.HeldDropped; set => S.HeldDropped = value; }
    private static bool _reflex;
    private static AISkill _queuedFor, _prefetchFor;
    private static int _queuedId;
    private static bool _applyQueuedNow, _reqPrefetch, _prefetchSkillDone;
    private sealed class Request { public void Abort() { AbortedRequests++; } public void Dispose() { } }
    private static Request _req;
    public static int AbortedRequests;
    public static int Kills, PrefetchDropped;
    private static RecentResults _recent = new RecentResults();
    private static bool _applying;
    private static int _reqId;
    private static bool _inCombat;
    public static bool InCombatNow => _inCombat;
    public static void SetCombatForTest(bool on) => _inCombat = on;
    private static float _retryAt;
    private static readonly List<float> _callTimes = new List<float>(), _peaceCallTimes = new List<float>();
    private sealed class PreparationProbe { public bool Prefetch, PrefetchCompleted; }
    private static void CancelPreparation(string why) { S.Preparation = null; _needCall = true; }
    public static void SeedPreparingPrefetch(AISkill skill) { _prefetchFor = skill; S.Preparation = new PreparationProbe { Prefetch = true }; }
    public static bool HasPreparingPrefetch => S.Preparation != null;
    public static bool PreparingPrefetchCompleted => S.Preparation?.PrefetchCompleted == true;
    private sealed class ApplyState
    {
        public PreparationProbe Preparation;
        public string _runKey, ExecutionReason;
        public bool _runProgress;
        public bool _cmTrimmed;   // 전투 판단지연 ①: InventoryChoiceSurface reads it (never set here: no trimmed build)
        public int ExecutionRevision, AskedExecutionRevision;
        public int ExecutionGoalRevision = -1, ExecutionRun;
        public string ExecutionGoalText = "";
        public AICandidate _nextHit, _held;
        public AISkill _nextHitFor;
        public int _nextHitId, _heldId, HeldDropped;
        public bool _nextHitNow;
        public object _fJob; public bool _fPending;   // remembered-frontier search state (AIBrain.ForgetPlace, ae09acf)
        public object _fJobCalc;   // scene replay S0w: the frontier search's calculation record
        public readonly System.Collections.Generic.Dictionary<string, (int x, int y)> _offerTiles = new System.Collections.Generic.Dictionary<string, (int, int)>();   // the offered tile an end carries
    }
    private static ApplyState S = new ApplyState();
    private static readonly DecisionsUsage Use = new DecisionsUsage();
    private static readonly DecisionsSettings Config = new DecisionsSettings();
    public static string LastEndedResult => _recent.Last ?? "";
    public static void SetBlockNote(string note, bool toolShort) { }
    internal static bool ChestApproachOn => false;
    internal static void ChestApproachClear() { }
    public static bool KeyMissing() => false;
    public static DecisionsUsage Usage() => Use;
    public static DecisionsSettings Settings() => Config;
    public static string StatusText(World w, Entity p) => Goal.Text;
    private static string Trim(string s, int max) => s ?? "";
    private static string MirrorNote(AICandidate candidate) => "";
    public static void SeedPending(AISkill selected)
    {
        _queued = new AICandidate { kind = "mine", key = "old-prefetch-Y" }; _queuedFor = selected;
        S._held = new AICandidate { kind = "mine", key = "old-held-Y" };
        S._nextHit = new AICandidate { kind = "hit", key = "old-next-hit" }; S._nextHitFor = selected;
        S._nextHitNow = false;
    }
    public static void SeedQueuedOnly(AISkill selected)
    {
        _queued = new AICandidate { kind = "mine", key = "chosen-next-Y" }; _queuedFor = selected;
    }
    public static bool QueuedReady => _queued != null && _applyQueuedNow;
    public static bool HasPendingChoices => _queued != null || S._held != null || S._nextHit != null || _applyQueuedNow || S._nextHitNow;
    public static bool HasInFlight => _req != null;
    public static void SeedInFlight() => _req = new Request();
    public static void ResetPending()
    {
        _queued = null; _queuedFor = null; _applyQueuedNow = false;
        _req = null; _reqPrefetch = _prefetchSkillDone = false; _prefetchFor = null;
        _recent.Clear();
        S.Preparation = null;
        AbortedRequests = 0;
    }
    public static void ApplyCandidate(AICandidate c, float now) => Apply(Harness.World, Harness.Player, now, c);
    public static void ApplyChosen(World w, Entity p, float now, string kind, string key = "")
        => Apply(w, p, now, new AICandidate { kind = kind, key = key, desc = kind });
    public static void ApplyMenu(World w, Entity p, float now, string action)
        => Apply(w, p, now, new AICandidate { kind = "inventory_menu", key = action, desc = action, inventoryMenu = new AIInventoryMenuChoice { action = action } });
    public static List<AICandidate> Surface(World w, Entity p, AIObservation o, List<AICandidate> ordinary) => InventoryChoiceSurface(w, p, o, ordinary);
    public static string RequestJson(string input, List<AICandidate> choices) => BuildJson(input, choices);
    public static bool BudgetAllows(float now) => CallBudgetOk(now);
    public static void ExhaustRate(float now) { _inCombat = false; _peaceCallTimes.Clear(); for (int i = 0; i < Config.maxCallsPerMinute; i++) _peaceCallTimes.Add(now); }
    public static void ExhaustCost() { _peaceCallTimes.Clear(); Use.usd = Config.monthlyCapUsd; }
    public static void ResetBudget() { _inCombat = false; _callTimes.Clear(); _peaceCallTimes.Clear(); Use.usd = 0; }
    public static string RetainedExecutionReason => S.ExecutionReason;
    public static int RetainedExecutionRevision => S.ExecutionRevision;
    public static void ResetExecutionObservations() => S = new ApplyState();
}
public class ProbeSkill : AISkill
{
    public int Ticks;
    public ProbeSkill(string key) { Key = key; Name = "selected mining"; }
    public override bool Start(World w, Entity p, float now) => true;
    public override BodyInput Tick(World w, Entity p, float now) { Ticks++; return new BodyInput { primary = true, slot = 1 }; }
    public void Observe(string key, string reason) => ObserveOnce(key, reason);
}
public sealed class TunnelSkill : ProbeSkill { public TunnelSkill() : base("dig") { } }
public sealed class GotoSkill : ProbeSkill { public GotoSkill() : base("goto") { } }
public sealed class LookSkill : ProbeSkill { public LookSkill() : base("look") { } }
public sealed class InvSkill : ProbeSkill { public InvSkill() : base("inv") { } }
public sealed class StepSkill : ProbeSkill { public StepSkill() : base("step") { } }
public sealed class HitOnceSkill : ProbeSkill { public HitOnceSkill() : base("hit") { } }
public sealed class ApproachSkill : ProbeSkill { public ApproachSkill() : base("approach") { } }
public sealed class HoldSkill : ProbeSkill { public HoldSkill() : base("hold") { } }
public sealed class ComboSkill : ProbeSkill { public ComboSkill() : base("combo") { } }
public sealed class AttackSkill : ProbeSkill { public AttackSkill() : base("attack") { } }
public sealed class BreakSkill : ProbeSkill { public BreakSkill() : base("break") { } }
public static class AITestSwitches { public static bool Test => false; public static bool CraftScript, ReportSlim, ChestSortActive; }   // the craft script and the slim report: off here (their own tests)
public static class AIMemory { public static string LastFrontierSearch => ""; public static int SeenCount => 0; public static string Ago(long unix) => ""; }
public static class Harness
{
    public static readonly List<string> Trace = new List<string>();
    public static readonly World World = new World();
    public static readonly Entity Player = new Entity();
    public static void Reset()
    {
        AIAgent.Cur = new AIAgent(); AIBody.Current = null; AIBody.Stops = 0; AIBody.Bag.Clear();
        AIBody.SlotObjects.Clear();
        AIBody.ResetTail(); AIEdge.TailAborts = AIEdge.TailStartCalls = 0; AIBrain.ResetPending();
        AIBrain.Observations.Clear(); AIBrain.Revision = 0; AIBrain._sd = false;
        AIBrain.ResetExecutionObservations();
        AIPlanner.Orders = new AIHostOrders(); AIPlanner.EndReports = AIPlanner.Replans = 0;
        AIPlanner.Cur = new AIPlanner.State(); AIPlayerSpikeMod.WorldId = "test";
        AIRecords.Writer = AIRecordWriter.Inline;
        AIPlanner.ResetTransport();
        AIGathering.LimitBlock = null;
        AIGoalFeatures.Done = false; AISmelt.Unused = null; Trace.Clear(); UnityEngine.Time.realtimeSinceStartup = 0;
        AIInventoryMenu.Reset();
        AIBrain.ResetBudget();
    }
}

// TEST ONLY /ai hold gate (ae09acf AITestControl): never held in these offline checks
public static class AITestControl { public static bool Held, UpperOff, ReturnHoldsReport; }

internal sealed class BuiltReport
{
    public int ReportId;
    public string ReportJson;
    public long Unix;
    public List<string> SentEvents;
    public int SentChestHostGen;
    public GoalFacts Goal;
    public ReportGearFacts Gear;
    public ReportStockFacts Stock;
    public ReportVitalsFacts Vitals;
    public ReportWorldFacts World;
}

public static class AIPlanReport
{
    public static string GearLine(World server, Entity player) => "";
    internal static readonly AIBuildLap Lap = new AIBuildLap();
    internal static string EscOf(string s)
    {
        var t = (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
        for (int i = 0; i < t.Length; i++)
            if (t[i] < ' ')
            {
                var c = t.ToCharArray();
                for (int j = i; j < c.Length; j++) if (c[j] < ' ') c[j] = ' ';
                return new string(c);
            }
        return t;
    }
}


// combat-options merge (2026-11-10): the fight skill's re-pick hook, read by the production apply slice
public interface IRepickable { void Repicked(float now); }

