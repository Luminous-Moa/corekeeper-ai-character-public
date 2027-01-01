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
namespace UnityEngine { public class Object { } }
namespace UnityEngine { public static class Time { public static float realtimeSinceStartup; public static int frameCount; } }   // frameCount: the frame profiler's frame alignment (6-끊김수정.md)
namespace Unity.Entities
{
    public struct Entity
    {
        public int Index, Version;
        public static Entity Null => default;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index;
        public static bool operator !=(Entity a, Entity b) => a.Index != b.Index;
        public override bool Equals(object other) => other is Entity e && this == e;
        public override int GetHashCode() => Index;
    }
    public sealed class EntityManager
    {
        public readonly Dictionary<Entity, Unity.Mathematics.float3> Positions = new Dictionary<Entity, Unity.Mathematics.float3>();
        public readonly Dictionary<Entity, int> Healths = new Dictionary<Entity, int>();
        public bool Exists(Entity entity) => true;
        public bool HasComponent<T>(Entity entity) => (typeof(T) == typeof(Unity.Transforms.LocalTransform)
            || typeof(T) == typeof(HealthCD)) && Positions.ContainsKey(entity);
        public T GetComponentData<T>(Entity entity)
        {
            if (typeof(T) == typeof(Unity.Transforms.LocalTransform))
                return (T)(object)new Unity.Transforms.LocalTransform { Position = Positions.TryGetValue(entity, out var p) ? p : Unity.Mathematics.float3.zero };
            return default;
        }
    }
    public sealed class World { public EntityManager EntityManager = new EntityManager(); public bool IsCreated = true; }
}

public enum ObjectID { None, WallDirtBlock, CopperOre, CopperBar, TinOre, Wood, CopperBreastArmor, YellowFirefly, HeartBerry, HeartBerryPlant, WoodHoe, WaterCan, HeartBerrySeed, GlowTulipSeed, CarrockSeed, RootSeed, CoralRootSeed, GleamRootSeed, RootPlant, SeedA, SeedB, SeedC, Torch, CopperWorkbench, Furnace, CookingPot, ScrapPart, SalvageAndRepairStation, UpgradeForge, IronPick, CopperSword, HealingPotion, CopperMiningPick }
public enum ObjectType { NonUsable, Eatable, CastingItem, Instrument }
public sealed class ObjectInfo { public ObjectType objectType; }
public static class PugDatabase
{
    public static readonly Dictionary<ObjectID, ObjectInfo> InfoMap = new Dictionary<ObjectID, ObjectInfo>();
    public static ObjectInfo GetObjectInfo(ObjectID id, int variation = 0) => InfoMap.TryGetValue(id, out var info) ? info : null;
    public static void ResetForTest() => InfoMap.Clear();
}
// EdgeCandidateRole comes from the linked Core/AICandidateAssembler.cs (D5: AIBrain.OnSkillEnded records failures through it)
// Life producers are exercised by the module adapters (life-craft-tests, life-cook-tests). This regression owns explicit controls.
public sealed class TunnelPlan { public readonly List<int2> path = new List<int2>(), walls = new List<int2>(); public int totalHits, damageFloorTiles; public bool partial, ShutLeg, noCloser, FrontAtEdge, nearFront; public AIWindowLeg.Gate front; public string frontWords = ""; }
public static class AITunnel
{
    internal sealed class MaterialPlans : IDisposable
    {
        public void Dispose() { }
    }
    internal static ToolShortSealInfo CheckToolShortSeal(World server, Entity player, IList<int2> stands) => default;
}
public static class AIApproach
{
    public static Func<IList<int2>, TunnelPlan> FirstCachedHook;
    public static TunnelPlan FirstCached(World server, Entity player, IList<int2> stands, out int2 stand, out string why)
    {
        stand = stands != null && stands.Count > 0 ? stands[0] : default;
        why = "";
        return FirstCachedHook != null ? FirstCachedHook(stands) : null;
    }
    public static AICandidate WalkCandidate(int2 stand, string label, bool progress)
        => new AICandidate { kind = "dig", key = $"dig:{stand.x},{stand.y}", tile = stand, targetLabel = label, progress = progress };
    public static void ResetForTest() { FirstCachedHook = null; }
}
public static class AIBasePlanPlace
{
    public static bool IsWalk(AICandidate c) => false;
    public static void ScriptFacts(out string wait, out string stop) { wait = stop = ""; }
    public static Func<int2, bool> InMainHook;
    internal static bool InMain(int2 p) => InMainHook != null && InMainHook(p);
    public static int PlaceSlotState(World server, ObjectID item) => -1;
    public static int GoalMainPlanSlotState(World server, Entity player, ObjectID item, string where) => -1;
    public static string DeferredSigFor(string member) => "";
    public static void ResetForTest() { InMainHook = null; }
}
public static partial class AIActLog
{
    public static void SkillEnded(AISkill skill) { }
    private static ActHeldBook<Held> S = new ActHeldBook<Held>();
    internal static void ResetBook() => S = new ActHeldBook<Held>();
}
public static class AIWayLayer
{
    internal static Func<int2, ObjectID, bool> PlacedWallCloser(World server, Entity player) => null;
    internal static WalkEnd EndOf(AISkill s, float now) => s.EndValue ?? Ended(s, now);
    internal static WalkEnd Ended(AISkill s, float now, (int x, int y)? offered = null, (int x, int y, string key)? dest = null) { var e = new WalkEnd { RunKey = s.Key ?? "", Reason = s.Reason ?? "", End = s.End, Stop = s.Stop, Time = now }; s.EndValue = e; return e; }
    // AIExpedition: the member's failure memory on the real Core (the member: AIAgent.Cur — a new one after Harness.Reset; the body
    // AIBody.PosValue, the clock Time.realtimeSinceStartup, the dig power AIBrain.PlanDamage)
    internal static class Memory
    {
        static AIAgent _who; static AIWayMemory _mem;
        internal static int ChestRank(int2 tile) => ChestRankForTest;
        internal static int ChestRankForTest;
        internal static AIWayMemory Of() { if (!ReferenceEquals(_who, AIAgent.Cur)) { _who = AIAgent.Cur; _mem = new AIWayMemory(); } return _mem; }
        internal static bool InBase(float x, float y) => Of().InBase(x, y);
        internal static bool Home(float x, float y) => Of().Home(x, y);
        internal static void NoteFight(string member, float at, float x, float y) => Of().NoteFight(at, x, y);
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
        internal static IWayNow NowFor((int x, int y) at, int room, float now) => NowHere();
        internal static void NotePlanNone(int2 t, string why, string key, bool fromBody) => Of().NotePlanNone(NowHere(), t.x, t.y, why, key, null, fromBody, 0);
        internal static void NoteChestToolSeal(int2 t, int need, int tested, (int x, int y)[] tiles, string why) => Of().NoteChestToolSeal(NowHere(), t.x, t.y, need, tested, tiles, why);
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
        internal static bool HasFledSpots => Of().FledSpots.Count > 0;
        internal static bool IsDangerSpotLive(string member, int spotId)
        {
            if (spotId < 0) return false;
            var mem = Of();
            for (int i = 0; i < mem.FledSpots.Count; i++)
                if (mem.FledSpots[i] != null && mem.FledSpots[i].Live && mem.FledSpots[i].Id == spotId) return true;
            return false;
        }
        internal static bool TryActiveDangerSpotForReport(string member, int spotId, float now, int hp, int maxHp, float hotLeft, bool hasHealFood, out float x, out float y, out float deferLeftSeconds)
        {
            x = 0f; y = 0f; deferLeftSeconds = 0f;
            if (spotId < 0) return false;
            var mem = Of();
            if (mem.FledSpots.Count == 0) return false;
            var fp = FightSpotParams.Default;
            mem.ExpireFled(now, fp, 0);
            for (int i = 0; i < mem.FledSpots.Count; i++)
            {
                var s = mem.FledSpots[i];
                if (s == null || !s.Live || s.Id != spotId) continue;
                bool gateNow = AIWayMemory.EvalGate(hp, maxHp, hotLeft, false, hasHealFood, new StepScriptParams(), fp);
                if (AIWayMemory.OutWhy(s, now, gateNow) == "") return false;
                var fl = s.Ev.Fled;
                x = fl.X; y = fl.Y;
                deferLeftSeconds = now < fl.DeferUntil ? fl.DeferUntil - now : 0f;
                return true;
            }
            return false;
        }
        internal static (bool avoidFled, bool exemptNearDest, bool followCloseIgnore, bool hasAllyPos, float allyX, float allyY)
            ResolveGoalFledPolicy(World server, Entity player, GoalKind step, bool workApproach,
                bool? hasKnownAlly = null, string allyKey = null, float allyX = 0f, float allyY = 0f)
        {
            var me = AIBody.Pos(server, player);
            bool known = !workApproach && step == GoalKind.Follow && hasKnownAlly == true;
            bool close = Of().UpdateFollowCloseIgnore(AIGoals.GoalRevision, allyKey, known, me.x, me.z, allyX, allyY);
            return (AIWayMemory.AvoidFledForGoal(step, workApproach, close), known && !close, close, known, allyX, allyY);
        }
        internal static bool EvalGateFor(IEnumerable<StepRow> rows, StepFacts f)
            => f != null && AIWayMemory.EvalGate(rows, f.Hp, f.MaxHp, f.HotPending, f.HotLeft, f.RecoveryWait, f.HasHealFood, new StepScriptParams(), FightSpotParams.Default);
        internal static bool TryGetFledSpotFacts(int spotId, out FledFacts facts)
        {
            foreach (var spot in Of().FledSpots)
                if (spot.Live && spot.Id == spotId) { facts = spot.Ev.Fled; return true; }
            facts = null; return false;
        }
        internal static bool IsDangerSpotActiveNow(World server, Entity player, string member, int spotId, float now, int hp, int maxHp,
            int hotPending, float hotLeft, IReadOnlyList<CombatFood> foods)
            => TryGetFledSpotFacts(spotId, out var fl) && (now < fl.DeferUntil || foods == null
                || !AIWayMemory.EvalLiveGate(foods, hp, maxHp, hotPending, hotLeft, false, new StepScriptParams(), FightSpotParams.Default));
        internal static (int x, int y, int r)[] ActiveFledAvoidZones(string member, float meX, float meY, bool gateNow, float now,
            bool hasDest = false, float destX = 0f, float destY = 0f, int skipSpotId = -1)
            => Of().ActiveFledAvoidZones(now, meX, meY, gateNow, FightSpotParams.Default, hasDest, destX, destY, skipSpotId);
        internal static (int x, int y, int r)[] ActiveFledAvoidZonesForLive(string member, float meX, float meY, float now,
            int hp, int maxHp, float hotLeft, bool hasHealFood, bool hasDest = false, float destX = 0f, float destY = 0f, int skipSpotId = -1)
            => ActiveFledAvoidZones(member, meX, meY, AIWayMemory.EvalGate(hp, maxHp, hotLeft, false, hasHealFood,
                new StepScriptParams(), FightSpotParams.Default), now, hasDest, destX, destY, skipSpotId);
        internal static List<(float x, float y, float r)> ActiveFledZones(float now, float meX, float meY, bool destStep,
            bool hasDest = false, float destX = 0f, float destY = 0f, int skipSpotId = -1)
            => Of().ActiveFledZones(now, meX, meY, destStep, FightSpotParams.Default, hasDest, destX, destY, skipSpotId);
        internal static bool HasActiveDangerForPoint(string member, float meX, float meY, float tx, float ty, float now, int hp, int maxHp, float hotLeft, bool hasHealFood)
        {
            var mem = Of();
            if (mem.FledSpots.Count == 0) return false;
            var fp = FightSpotParams.Default;
            bool gateNow = AIWayMemory.EvalGate(hp, maxHp, hotLeft, false, hasHealFood, new StepScriptParams(), fp);
            return mem.PeekDanger(meX, meY, tx, ty, gateNow, now, fp, out _, out _, null);
        }
        internal static bool HasActiveDangerAt(float x, float y, float now, int hp, int maxHp, float hotLeft, bool hasHealFood)
        {
            var mem = Of();
            if (mem.FledSpots.Count == 0) return false;
            var fp = FightSpotParams.Default;
            bool gateNow = AIWayMemory.EvalGate(hp, maxHp, hotLeft, false, hasHealFood, new StepScriptParams(), fp);
            return mem.HasActiveDangerAt(x, y, gateNow, now, fp, out _, out _);
        }
    }
    // the goal chest's direct errand asked as named (the game side's AIWayLayer.Choices.AskNamed, on the real Core)
    internal static class Choices
    {
        internal static bool WayLost(string key) => Memory.Of().LastByKey(key, r => r.Ev.NoWayEnd, Memory.Here()) != null;
        internal static WayVerdict AskNamed(string kind, string key)
        {
            var mem = Memory.Mem; var me = Memory.Here();
            var a = new WayChoiceAsk { Kind = kind, Key = key };
            if (WayNotes.ErrandChestTile(key, out int x, out int y)) { a.HasTile = true; a.X = x; a.Y = y; }
            return mem.AskChoice(WayChooser.Named, a, me);
        }
    }
    internal static class Facts
    {
        internal static WayValue? FromPlan(TunnelPlan plan, float now, Func<int2, ObjectID, bool> placed) => null;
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
public static class AICook
{
    public sealed class Selection { }
    public const string PotWalkLabel = "조리대";
    public static bool ScriptNoWay;
    public static string ScriptMaterialShortWhy(World server, Entity player) => "";
    public static string CookNoteForTest = "";
    public static float CookLeftForTest = 0f;
    public static void MarkStepOwedNow() { }
    public static void LostSaid() { }
    public static void ScriptFacts(World s, Entity p, out int a, out float b, out string cookNote, out string d, out bool e, string targetKey = null) { a = 0; b = CookLeftForTest; cookNote = CookNoteForTest; d = ""; e = false; }
    public static void ScriptFacts(World s, Entity p, out int a, out float b, out string cookNote, out string d, out bool e, out bool puttingWait, string targetKey = null) { a = 0; b = CookLeftForTest; cookNote = CookNoteForTest; d = ""; e = false; puttingWait = false; }
}
public static partial class AISmelt
{
    public static string ScriptStationId = "", ScriptWhy = "", ScriptWalkStation = "";
    public static bool ScriptNoWay;
    public static bool TakeFactsForMe(out int mine, out int coming) { mine = coming = 0; return false; }
    public sealed class Selection { public string Mode = "", Key = ""; } public static void OnGoalSet(Unity.Entities.World w, Unity.Entities.Entity p, AIGoal g) { }   // 2026-11-08 자동 가공 boundary (life-smelt-tests runs the real one)
    public static string ApproachBlockFactForTest = "";
    internal static string ApproachBlockFact(World w, Entity p, AIGoal g, string targetKey, int tx, int ty) => ApproachBlockFactForTest;
    public static string Unused;   // 재실기 N7: what the finished smelt step took that no later step uses (life-smelt-tests checks the real one)
    public static string UnusedAfterStep(string source, string goalText) { string u = Unused; Unused = null; return u; }
    public static int PutUnits, ReceivedUnits;
    internal static void StepProgress(out int putUnits, out int received) { putUnits = PutUnits; received = ReceivedUnits; }
    internal static void StepProgressReadOnly(out int putUnits, out int received) { putUnits = PutUnits; received = ReceivedUnits; }
}
public sealed class AICraftSelection { }
public sealed class MaintenanceRequest
{
    public string Mode = "", Where = "";
    public int SourceSlot = -1, InputSlot = -1;
    public SlotPin Pin;
    public Entity Station;
    public int2 Tile;
    public ContainedObjectsBuffer BeforeItem;
    public int ExpectedAmount, BeforeLevel;
    public long PendingRun;
}
public static class AICraft
{
    public static int MainCount(World world, Entity player, ObjectID item) => AIBody.Bag.TryGetValue(item, out int n) ? n : 0;
    public static string ExecutorRefuses(World world, ObjectID item) => null;
    public static Func<AIMemory.Station, List<int2>> StandTilesForHook;
    public static List<int2> StandTilesFor(World world, Entity player, AIMemory.Station station)
        => StandTilesForHook != null ? StandTilesForHook(station) : new List<int2>();
    public static void ResetForTest() { StandTilesForHook = null; }
}
public static partial class AILife
{
    public static LifeResultFact ResultFact
    {
        get => Sync().ResultFact;
        set
        {
            var s = Sync();
            s.ResultFact = value;
            s.ResultTimelineSeq = value != null ? AITimelineSeq.Next() : 0;
        }
    }
    public static int ResultRun { get => Sync().ResultRun; set => Sync().ResultRun = value; }
    public static int ResultGoalRev { get => Sync().ResultGoalRev; set => Sync().ResultGoalRev = value; }
    private sealed class FarmReceipt : ILifeResult
    {
        public int ConfirmedWork { get; set; }
        public int ConfirmedReceived => 0;
        public int RequestedWork => ConfirmedWork;
        public string ResultStage => "";
    }
    public static int ConfirmedWorkCount
    {
        set
        {
            var s = Sync();
            s.Progress.Reset(s.Goal, AIGoals.GoalRevision);
            s.Progress.Record(-1, ProgressKey(ForGoal(s.Goal)), new FarmReceipt { ConfirmedWork = value });
        }
    }
    public static void ResetForTest() { Reset(); }
}
public struct HealthCD { public int health; }
public static class AISlot { public const int Body = 2, Brain = 3, Planner = 8, Goals = 15, BaseEdge = 16, PlaceGoal = 17, LifeTree = 18, Expedition = 19, Count = 27; }
public sealed class AIAgent
{
    public string Name = "Gemini";
    public string Id = "gemini";
    public readonly object[] Slots = new object[AISlot.Count];
    public static AIAgent Cur = new AIAgent();
    public static AIAgent InScope => Cur;
    public static AIAgent[] All = new AIAgent[0];
    public static AIAgent ById(string id) => Cur != null && Cur.Id == id ? Cur : Array.Find(All, a => a.Id == id);
    public static AIAgent Find(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        string t = token.Trim().ToLowerInvariant();
        if (Cur != null && (t == Cur.Id.ToLowerInvariant() || t == Cur.Name.ToLowerInvariant())) return Cur;
        foreach (var a in All)
            if (a != null && (t == a.Id.ToLowerInvariant() || t == a.Name.ToLowerInvariant())) return a;
        return null;
    }
    public T Peek<T>(int slot) where T : class => Slots[slot] as T;
    public struct Scope : IDisposable
    {
        internal AIAgent prev;
        public void Dispose() { Cur = prev; }
    }
    public static Scope Enter(AIAgent a)
    {
        var s = new Scope { prev = Cur };
        Cur = a;
        return s;
    }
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
    public static string WorldIdNow => WorldId;
    public static bool IsJoined(AIAgent a) => a != null && (ReferenceEquals(a, AIAgent.Cur) || Array.IndexOf(AIAgent.All,a) >= 0);
    public static Entity ServerPlayerOf(AIAgent a) => new Entity { Index = Array.IndexOf(AIAgent.All,a) + 1 };
    internal static List<MentionName> MentionNames => AIMention.Members(Array.ConvertAll(AIAgent.All, a => (a.Id, a.Name)));
    public static int ErrorReplies;
    public static string LastErrorReply;
    public static Exception LastError;
    public static int HostCommandSeq;
    public static int ErrorCount;
    public static Action<string> OnLog;
    public static void Log(string message) { Harness.Trace.Add(message); OnLog?.Invoke(message); }
    public static void LogInfo(string message) => Log(message);
    public static void Reply(string message, ChatKind kind = ChatKind.Status, string repeatKey = null)
    {
        if (kind == ChatKind.Error) { ErrorReplies++; LastErrorReply = message; }
        Harness.Trace.Add(message);
    }
    public static void LogError(string message, Exception error = null) { ErrorCount++; LastError = error; Harness.Trace.Add(error != null ? message + " " + error.Message : message); }
}
public static class AIWorldSettings
{
    public static List<string> Members(string worldId) => new List<string>();
}
public static class AIPlaceGoal
{
    public static Func<World, Entity, GoalTargetVerdict> EvaluateGotoTargetHook;
    public static GoalTargetVerdict EvaluateGotoTarget(World server, Entity player)
        => EvaluateGotoTargetHook != null ? EvaluateGotoTargetHook(server, player) : GoalTargetVerdict.Valid();
    internal static string Resolve(World server, Entity player, PlaceRef r, out PlaceTarget target)
    {
        target = r.HasTile ? new PlaceTarget { Center = new int2(r.X, r.Y), Label = "target" } : null;
        return target == null ? "no target" : null;
    }
    public static string CheckGoto(World w, Entity p, string where) => null;
    public static string CheckPlace(World w, Entity p, string item, int n, string where) => null;
    public static void OnGoalSet(World w, Entity p, AIGoal goal, PlaceRef r) { }
    public static string NoChoiceWhy => NoChoiceTextValue;
    public static bool NoChoiceNoWay;
    public static int PlacedSinceStart(ObjectID item) => 0;
    public static string NoChoiceTextValue = "";
    public static PlaceNoChoiceFact NoChoiceValue = PlaceNoChoiceFact.Empty;
    public static string NoChoiceText(GoalKind kind) => !NoChoiceValue.IsEmpty ? AIReportObs.RenderPlaceNoChoice(NoChoiceValue.WithIsGoto(kind == GoalKind.Goto)) : NoChoiceTextValue;
    internal static PlaceNoChoiceFact PeekNoChoice(GoalKind kind)
    {
        if (NoChoiceValue != null && !NoChoiceValue.IsEmpty) return NoChoiceValue.WithIsGoto(kind == GoalKind.Goto);
        return string.IsNullOrEmpty(NoChoiceTextValue) ? PlaceNoChoiceFact.Empty : new PlaceNoChoiceFact(kind == GoalKind.Goto, PlaceNoChoiceKind.NoSpot, NoChoiceTextValue);
    }
    internal static string PeekNoChoiceText(GoalKind kind) => NoChoiceText(kind);
    public static void LogChanged(string key, string msg) => AIPlayerSpikeMod.Log(msg);
    public static string ApproachBlockFactForTest = "";
    internal static string ApproachBlockFact(World server, Entity player, int x, int y) => ApproachBlockFactForTest;
    public static bool PlacingDone;      // placed, its chest's contents still picked up
    public static bool WaitingForBagTidy;
    public static int PickupPickedCount() => 0;
    internal static void FinishPickupShort(string why) { }
    public static Action OnEndContents;  // the script ended that
    internal static void EndContents(World server, string why) => OnEndContents?.Invoke();
}
public static class AIGoalFeatures
{
    public static bool Done;
    public static bool TargetLost;
    public static string TargetLostWhy = "ore:TinOre@159,47 — 지금 보이는 칸에 그 광석이 없음";
    public static StepWhy TargetLostKind = StepWhy.WrongWhere;
    public static IReadOnlyList<string> TargetLostItems;
    public static int TryEndTargetLostCalls;
    public static string StallNoteText = "no accessible facility";
    public static bool TryEndTargetLost(World w, Entity p, GoalKind kind, float now, out string why, out StepWhy stepWhy, out IReadOnlyList<string> relatedItems)
    {
        TryEndTargetLostCalls++;
        if (kind == GoalKind.Goto && TargetLost)
        {
            why = TargetLostWhy ?? "";
            stepWhy = TargetLostKind;
            relatedItems = TargetLostItems;
            return true;
        }
        why = "";
        stepWhy = StepWhy.None;
        relatedItems = null;
        return false;
    }
    public static bool TryDone(World w, Entity p, GoalKind kind, out GoalCompletionFact fact, out string pendingNote)
    {
        fact = GoalCompletionFact.Empty;
        pendingNote = "";
        if (AIGoals.Goal?.kind == GoalKind.Use) return false;   // as production TryDoneImpl: a use goal is not done by the bag record
        if (AIInventory.OwnsGoal(AIGoals.Goal))
        {
            bool ok = AIInventory.GoalDone(w, p, out string note);
            if (ok) fact = string.IsNullOrEmpty(note) ? GoalCompletionFact.Empty : GoalCompletionFact.Domain(note);
            else pendingNote = note ?? "";
            return ok;
        }
        if (kind == GoalKind.Grave && Done)
        {
            if (AIBrain.MoveScriptGraveTidyHolds(w, p, out string wait)) { pendingNote = wait ?? ""; return false; }
            fact = GoalCompletionFact.Domain("내 무덤 회수 완료");
            return true;
        }
        if (Done) fact = GoalCompletionFact.Domain("arrived");
        return Done;
    }
    public static string StallNote(World w, Entity p, GoalKind kind)
    {
        if ((kind == GoalKind.Sleep || kind == GoalKind.Use) && AIBrain.CraftScriptDirectBusy()) return "";
        if (kind == GoalKind.Look || kind == GoalKind.SortChest) return "";   // as production: no stall words of their own
        if (kind == GoalKind.Sleep) { AIBed.ScriptSleepRow(w, p, out string noBed); return noBed ?? ""; }
        if (AIInventory.OwnsGoal(AIGoals.Goal)) return StallNoteText != "no accessible facility" ? StallNoteText : AIInventory.StallNote(w, p);
        return StallNoteText;
    }
}
public static class AIBed
{
    public static Func<World, Entity, (AICandidate row, string why)> ScriptSleepRowHook;
    public static AICandidate ScriptSleepRow(World w, Entity p, out string why)
    {
        why = null;
        if (AIGoals.Goal?.kind != GoalKind.Sleep) return null;
        if (ScriptSleepRowHook != null)
        {
            var r = ScriptSleepRowHook(w, p);
            why = r.why;
            return r.row;
        }
        why = AIBedChoice.NoneInView;
        return null;
    }
    public static void ResetForTest() => ScriptSleepRowHook = null;
}
// Inventory engine/Unity is tested in its separate adapter. This boundary supplies observed receipts to real AIGoals.
public sealed class AIInventoryMove { public string mode = ""; public string key = ""; public Entity fromEntity, toEntity; public int from = -1, to = -1, count = 1; public int2 errandTile; public ObjectID errandItem; public AIGoal goal; public bool salvageTake; public int salvageGoalRev; }
public static class AIInventoryBulk
{
    public static bool SortBagOffered = true;
    public static string SortBagStaleWhy;
    internal static List<AIInventoryMove> Moves(World w, Entity p, string kind, Entity chest, bool sortOnly = false)
        => kind == "bag" && SortBagOffered ? new List<AIInventoryMove> { new AIInventoryMove { mode = "sort_bag", fromEntity = p, toEntity = p } } : new List<AIInventoryMove>();
    internal static string Stale(World w, Entity p, AIInventoryMove m) => SortBagStaleWhy;
    public static void ResetForTest() { SortBagOffered = true; SortBagStaleWhy = null; }
}
public static partial class AIInventory
{
    internal static bool IsBaseWhere(string where) => where == "base" || (where?.StartsWith("base:area:", StringComparison.Ordinal) ?? false);
    internal static InventoryDropProgress DropProgress;
    internal static InventoryDropProgress DropFor(AIGoal g) => g?.kind == GoalKind.Drop ? DropProgress : null;
    internal static bool DropUnconfirmed(PlanStep step) => DropProgress?.Owns(step) == true && DropProgress.Unconfirmed;
    public static Func<World, Entity, bool?> CarriedBagFullHook;
    internal static bool? CarriedBagFull(World world, Entity player) => CarriedBagFullHook != null ? CarriedBagFullHook(world, player) : false;
    internal static HashSet<int2> VisibleChestTiles(World world, Entity player) => new HashSet<int2>();
    internal static bool IsActiveTakeChest(World world, Entity player, AIBase.ChestMem chest, HashSet<int2> visibleTiles = null, long nowUnix = 0) => true;
    public static Func<World, Entity, (AICandidate row, string why)> ScriptUseRowHook;
    internal static AICandidate ScriptUseRow(World world, Entity player, out string why)
    {
        why = null;
        if (AIGoals.Goal?.kind != GoalKind.Use) return null;
        if (ScriptUseRowHook != null)
        {
            var r = ScriptUseRowHook(world, player);
            why = r.why;
            return r.row;
        }
        why = InvalidUseWhy(AIGoals.Goal.item, 0) ?? "가방·파우치에 물품이 없음";
        return null;
    }
    // look / sort_chest: the chest pick (Core AIChestPointRules on the world's chests in the product) and the goal's errand row
    public static Func<GoalKind, string, ChestPointPick> PickChestPointHook;
    public static int PickChestPointCalls;
    internal static ChestPointPick PickChestPoint(World world, Entity player, GoalKind kind, string where)
    {
        PickChestPointCalls++;
        return PickChestPointHook != null ? PickChestPointHook(kind, where) : new ChestPointPick { Found = false, Why = AIChestPointRules.NoChestWhy(where) };
    }
    public static Func<AIGoal, int2, (AICandidate row, string why)> ScriptChestPointRowHook;
    public static AICandidate ChestErrandRowForTest(AIGoal g, int2 tile)
    {
        string mode = g.kind == GoalKind.SortChest ? "errand_sort" : "errand_look";
        string key = $"inventory:{mode}:{tile.x},{tile.y}:0:-1:-1:1";
        return new AICandidate { kind = "inventory", actionMode = mode, key = key, progress = true, inventory = new AIInventoryMove { mode = mode, key = key, errandTile = tile, goal = g } };
    }
    internal static AICandidate ScriptChestPointRow(World world, Entity player, AIGoal g, int2 tile, out string why)
    {
        why = null;
        if (ScriptChestPointRowHook == null) return ChestErrandRowForTest(g, tile);
        var r = ScriptChestPointRowHook(g, tile);
        why = r.why;
        return r.row;
    }
    public static Func<string, string> ChestPointKnownWhyHook;   // null: every where names a known chest
    internal static string ChestPointKnownWhy(World world, Entity player, string where) => ChestPointKnownWhyHook?.Invoke(AIChestPointRules.GoalWhere(where));
    public static void ResetChestPointForTest() { PickChestPointHook = null; PickChestPointCalls = 0; ScriptChestPointRowHook = null; ChestPointKnownWhyHook = null; }
    public static bool ChestOpen;   // 3차 실기 검수 (DropOwedCall closes an open chest)
    internal static void CloseChest() { ChestOpen = false; }
    public static bool Observed;
    public static int MovedForTake;
    public static void RecordTakeReceiptForTest(int delta)
    {
        MovedForTake += delta;
        if (AIGoals.Goal != null && AIGoals.Goal.kind == GoalKind.Take && AIGoals.Goal.count > 0 && MovedForTake >= AIGoals.Goal.count)
            Observed = true;
    }
    public static string FloorLeftForTest;
    public static string NamedChestWhereForTest;
    public static int2 NamedChestTileForTest;
    public static bool OwnsGoal(AIGoal goal) => goal != null && (AIGoalKinds.IsInventory(goal.kind)
        || goal.kind == GoalKind.Store && (goal.item != ObjectID.None || goal.count > 0 || goal.keep >= 0 || goal.slot >= 0 || !string.IsNullOrEmpty(goal.where)));
    public static void GoalSet(World world, Entity player, AIGoal goal) { Observed = false; MovedForTake = 0; LastResultText = ""; }
    internal static void CarryUseProgress(AIGoal goal, int done)
    {
        if (goal != null && goal.kind == GoalKind.Use && done > 0)
            MovedForTake = Math.Max(MovedForTake, done);
    }
    public static string LastResultText = "";
    public static bool GoalDone(World world, Entity player, out string note)
    {
        bool byCount = AIGoals.Goal != null && AIGoals.Goal.kind == GoalKind.Take && AIGoals.Goal.count > 0 && MovedForTake >= AIGoals.Goal.count;
        bool done = Observed || byCount;
        note = done ? "actual inventory receipt" : "";
        return done;
    }
    public static string StallNote(World world, Entity player) => "no current inventory choice";
    public static string CheckGoal(World world, Entity player, GoalKind kind, ObjectID item, int count, string where, int keep, int slot) => null;
    public static Func<World, Entity, string, bool> RecipientVisibleHook;
    internal static bool RecipientVisible(World world, Entity player, string name) => RecipientVisibleHook != null ? RecipientVisibleHook(world, player, name) : true;
    internal static string CheckGiveRecipient(World world, Entity player, string where, out Entity target, out float3 pos, out string name, out bool live, out float dist)
    { target = Entity.Null; pos = default; name = ""; live = false; dist = -1f; return null; }
    public static readonly Dictionary<(Entity, int), ContainedObjectsBuffer> TestSlots = new Dictionary<(Entity, int), ContainedObjectsBuffer>();
    internal static bool Read(World world, Entity entity, int slot, out ContainedObjectsBuffer value) => TestSlots.TryGetValue((entity, slot), out value);
    internal static void WatchSlots(World world, Entity player) { }
    internal static InventoryStamp Stamp(ContainedObjectsBuffer x) => new InventoryStamp((int)x.objectID, x.variation, 0, x.amount, 0, false);
    internal static bool Identity(ContainedObjectsBuffer a, ContainedObjectsBuffer b) => a.objectID == b.objectID && a.variation == b.variation;
    internal static string Text(ContainedObjectsBuffer x) => x.objectID.ToString();
    public static Func<AIGoal, int> MovedForGoalFn;
    public static int MovedForGoal(AIGoal goal) => MovedForGoalFn != null ? MovedForGoalFn(goal) : MovedForTake;
    public static int MovedOfLastGoal() => 0;
    internal static bool Delivered(AIGoal g) => false;   // the give step (salvage) has its own tests
    public static bool ChestIsOpen => ChestOpen;
    internal static string FloorLeft(AIGoal g) => FloorLeftForTest;
    internal static void AllowShareShort(AIGoal g)
    {
        if (g == AIGoals.Goal && AIShareRules.TakeShortDone(MovedForTake, g.count, true)) Observed = true;
    }
    internal static string GoalChestWhere(string mode, out int2 tile) { tile = NamedChestTileForTest; return NamedChestWhereForTest; }
}
public static partial class AIBody
{
    public static float3 PosValue;   // 3차 실기 검수: the body position the tests move
    public static float3 Pos(World world, Entity player) => AIAgent.All?.Length > 1 && world != null
        && world.EntityManager.Positions.TryGetValue(player, out var position) ? position : PosValue;
    public static Entity HostEntity(World world) => Entity.Null;
    public static float3 HostPosition(World world, Entity player) => float3.zero;
    public static int2 TileOf(float3 pos) => new int2((int)pos.x, (int)pos.z);
    public static AISkill Current;
    internal static AISkill PeekCurrent() => Current;
    public static int Stops, KeepTailStops;
    public static bool TailRunning => S.tailOn && Current != null && Current.Status == SkillStatus.Running;
    private sealed class BodyState
    {
        public int runSeq;
        public bool tailOn;
        public SkillStatus tailStatus;
        public string tailReason = "";
        public FailureReasonFact tailFailure;
        public SkillEnd tailEnd;
        public readonly PressQueue use = new PressQueue();
    }
    private static BodyState S = new BodyState();
    public static int UseAsked => S.use.asked;
    public static int NextUseId => S.use.asked + 1;
    public static bool TailOn => S.tailOn;
    public static void AskUseForTest(BodyInput bi, float now) { if (bi.usePress > 0) S.use.Ask(bi.usePress, now); }
    public static Dictionary<ObjectID, int> Bag = new Dictionary<ObjectID, int>();
    public static Dictionary<int, ObjectID> SlotObjects = new Dictionary<int, ObjectID>();
    public static ObjectID SlotItem(World world, Entity player, int slot, out bool broken) { broken = false; return SlotObjects.TryGetValue(slot, out var item) ? item : ObjectID.None; }
    public static void FillInventoryCounts(World w, Entity p, Dictionary<ObjectID, int> dst)
    {
        dst.Clear();
        foreach (var kv in Bag) dst[kv.Key] = kv.Value;
    }
    public static Dictionary<ObjectID, int> InventoryCounts(World w, Entity p) => new Dictionary<ObjectID, int>(Bag);
    public static Func<World, Entity, ObjectID, bool> BagHasRoomForHook;
    public static bool BagHasRoomFor(World w, Entity p, ObjectID item) => BagHasRoomForHook != null ? BagHasRoomForHook(w, p, item) : true;
    private static bool IsDown(World w, Entity p) => false;
    private static void DropPress(string why, float now) { S.use.Drop(why, now); }
    private static void EnsureHostDoorOwed(World w, Entity p) { }
    private static void ForceClearDoorObs() { }
    public static void ResetTail() => S = new BodyState();
    public static void BeginTail()
    {
        S.tailOn = true; S.tailStatus = SkillStatus.Done;
        S.tailReason = "selected mining complete"; S.tailFailure = default; S.tailEnd = SkillEnd.None;
    }
    public static int StartSkillCalls;
    public static void CompleteCurrentForTest(World w, Entity p, float now, bool down = false) => CompleteOrStartTail(w, p, now, down);
    public static bool TickTailForTest(World w, Entity p, float now) => TickClosingTail(w, p, now, out _);
    public static void StartSkill(World w, Entity p, AISkill skill, float now)
    {
        if (AIDetonate.RefuseStart(skill, now)) return;
        if (Current != null && Current.Status == SkillStatus.Running)
        {
            Current.Status = SkillStatus.Cancelled;
            Current.Reason = "새 기술 " + skill.Name + "(으)로 바뀜";
            EndSkill(w, p, now);
        }
        StartSkillCalls++;
        skill.StartTime = now;
        if (skill.Run <= 0) skill.Run = ++S.runSeq;
        else if (skill.Run > S.runSeq) S.runSeq = skill.Run;
        skill.BindObservationGoal();
        bool ok;
        try { ok = skill.Start(w, p, now); }
        catch (Exception e)
        {
            ok = false;
            skill.Status = SkillStatus.Failed;
            skill.Reason = "시작 오류: " + e.GetType().Name;
        }
        Current = skill;
        if (!ok || skill.Status != SkillStatus.Running)
        {
            if (skill.Status == SkillStatus.Running) skill.Status = SkillStatus.Failed;
            EndSkill(w, p, now);
        }
    }
}
public static partial class AIPlanner
{
    // Real AIPlanner.State, Disable, Reset, TurnOn, OnHostSaid, OnHostGoal, Answer, Apply, CheckReason, etc.
    // are extracted from AIPlanner.cs in run.ps1; Delivery and Events are compiled whole in ExecutionTests.csproj.
    internal static State Cur
    {
        get => AIAgent.Cur.Get<State>(AISlot.Planner);
        set => AIAgent.Cur.Slots[AISlot.Planner] = value;
    }
    public static AIHostOrders Orders
    {
        get => Cur.Orders;
        set
        {
            Cur.Orders.Clear();
            if (value != null) foreach (var o in value.OpenAll()) Cur.Orders.Add(o, null);
        }
    }
    public static int EndReports, Replans;
    private static bool? _isWatchingOverride;
    public static bool IsWatching { get => _isWatchingOverride ?? Watching; set => _isWatchingOverride = value; }
    public static void ClearIsWatchingOverrideForTest() => _isWatchingOverride = null;
    public static int BlockedAgain(string item, float now) => 0;
    public static bool DepositFirstRecheckResult, EmptyTakeRecheckResult, BlockedRecheckResult;
    public static string EmptyTakeRecheckText;
    public static int DepositFirstRecheckCalls, EmptyTakeRecheckCalls, BlockedRecheckCalls;
    internal static bool DepositFirstRecheck(World s, Entity p, float now, string why) { DepositFirstRecheckCalls++; return DepositFirstRecheckResult; }
    internal static bool EmptyTakeRecheck(World s, Entity p, float now, out string text) { EmptyTakeRecheckCalls++; text = EmptyTakeRecheckText; return EmptyTakeRecheckResult; }
    internal static bool BlockedRecheck(World s, Entity p, float now, string why) { BlockedRecheckCalls++; return BlockedRecheckResult; }
    public static void ResetRecheckForTest()
    {
        DepositFirstRecheckResult = EmptyTakeRecheckResult = BlockedRecheckResult = false;
        EmptyTakeRecheckText = null;
        DepositFirstRecheckCalls = EmptyTakeRecheckCalls = BlockedRecheckCalls = 0;
    }
}
// 실기 D9 (29be7435): AIGoals checks and sets the recover_grave goal through AIGrave; grave tracking is game state.
public static class AIGrave
{
    public const string GroundKeyHead = "graveground:";
    public struct Lost { public Entity e; public int2 tile; public float dist; }
    public static readonly List<Lost> Visible = new List<Lost>();
    public static List<Lost> VisibleLostGraves(World w, Entity p, float3 me) => Visible;
    public static string CheckGoal(World w, Entity p, string where, bool fromHost = false) => null;
    public static void OnGoalSet(World w, Entity p, AIGoal g) { }
    public static void NoteExternalBagGain(string itemId, int count) { }
}
public sealed class AIAction { public Func<World, Entity, AICandidate, string> Stale; }
public static partial class AIActions
{
    public static Func<AICandidate, AISkill> MakeHook;
    public static Func<World, Entity, AICandidate, string> StaleHook;
    public static AISkill Make(AICandidate c)
    {
        if (MakeHook != null) { var h = MakeHook(c); if (h != null) return h; }
        if (c.kind == "sleep") return new SleepSkill(c.key);
        if (c.kind == "inventory" && c.inventory != null && (c.inventory.mode == "use" || AIInventory.Errand(c.inventory.mode))) return new InventorySkill(c.inventory) { Key = c.key ?? "inventory:use" };
        if (c.kind == "wait") return c.entity != Entity.Null ? (AISkill)new HostWatchSkill(c.entity, c.targetLabel) : new WaitSkill { Key = string.IsNullOrEmpty(c.key) ? "wait" : c.key };
        if (c.kind == "farm") return new FarmSkill(c.key);
        if (c.kind == "maintain") return new MaintenanceStationSkill(c.key);
        return c.kind == "mine" || c.kind == "gather_group" || c.kind == "explore" || c.kind == "travel" || c.kind == "retreat" || c.kind == "away" || c.kind == "craft" || c.kind == "follow"
            || c.kind == "dig" || c.kind == "grave" || c.kind == "edgerepair" ? new ProbeSkill(c.key) : null;
    }
    private static AIAction Of(AICandidate candidate) => StaleHook != null ? new AIAction { Stale = StaleHook } : null;
    public static void ResetForTest() { MakeHook = null; StaleHook = null; }
}
public static class AIVitals
{
    public sealed class DownInfo { public string Goal = ""; }
    public static int Downs; public static DownInfo LastDown; public static void NoteChoice(string why) { }
    public static bool DownLossPending => false;   // the loss after a down (its own tests)
    public static string RecoverBlockedWhere() => null;
    public static readonly List<bool> GraveHelpAnsweredLog = new List<bool>();
    public static Action<bool> OnGraveHelpAnswered;
    public static void GraveHelpAnswered(bool taken) { GraveHelpAnsweredLog.Add(taken); OnGraveHelpAnswered?.Invoke(taken); }
    public static bool HelpGraveForTest;
    public static bool HasHelpGrave() => HelpGraveForTest;
    public static void GraveHelpHeard(string text, bool direct) { }
    public static void GraveHelpSaid(string decision, string say, bool helpGrave) { }
    public static int LostSince(int hp0, int hpNow) => AIBaseGuard.HurtAmount(hp0, hpNow, int.MaxValue);
    public static List<int> TrackedGraves() => AIGrave.Visible.ConvertAll(x => x.e.Index);
    public static Dictionary<string, int> NoteReturnedFromPicker(string pickerName, string itemId, int count) => null;
    public static void ResetForTest() { Downs = 0; LastDown = null; HelpGraveForTest = false; GraveHelpAnsweredLog.Clear(); OnGraveHelpAnswered = null; }
}
// The game side of the goal's chest errands. The first supply (GoalChestFirst) and its mark (IsGoalChestDirect) are the
// product's, extracted into .generated/InventoryChoiceSurface.cs; the errand GoalChestDirect would build from chests and the bag is
// ChestErrandHook.
public static partial class AIInventoryMenu
{
    internal static AICandidate IdleStoreRow(World world, Entity player, AIObservation obs, ObjectID item, int want, string where, string currentKey, out ChestBlock block, int slot = -1)
    {
        block = ChestBlock.FromErrand(ErrandFailKind.WalkBlocked, "deposit route unavailable");
        return null;
    }
    internal static AICandidate IdleTakeRow(World world, Entity player, AIObservation obs, ObjectID item, int want, string where, string currentKey, out ChestBlock block, int slot = -1, int variation = -1, int dur = -1)
    {
        block = ChestBlock.FromErrand(ErrandFailKind.WalkBlocked, "take route unavailable");
        return null;
    }
    public static int2? NextPreferredChest;
    public static void SetNextPreferredChest(int2? tile) => NextPreferredChest = tile;
    public static Func<World, Entity, AIObservation, string, AICandidate> ChestErrandHook;
    public static bool ReadableForTest = true;
    private static bool Readable(World world, Entity player) => ReadableForTest;
    private static AICandidate GoalChestDirect(World world, Entity player, AIObservation observation, string currentKey, ChestBlocks blocks = null) => ChestErrandHook?.Invoke(world, player, observation, currentKey);
    // the pointed chest's approach probe (the product asks the chest memory and the way; here the test says what they give)
    public static Func<int2, Func<int2, bool>, DestApproachProbe> ChestPointProbeHook;
    public static readonly List<int2> ChestPointProbeTiles = new List<int2>();
    internal static DestApproachProbe ProbeChestPointApproach(World world, Entity player, int2 tile, Func<int2, bool> allowChest)
    {
        ChestPointProbeTiles.Add(tile);
        return ChestPointProbeHook != null ? ChestPointProbeHook(tile, allowChest) : default;
    }
    public static DestApproachProbe ChestPointProbe(int2 tile, int routeSteps) => new DestApproachProbe
    {
        Eligible = true, DirectNamed = true, RouteSteps = routeSteps, X = tile.x, Y = tile.y, Prefix = "지목 상자 접근",
        TargetLabel = $"지목 상자 ({tile.x},{tile.y})", TargetKey = $"chest:{tile.x},{tile.y}", RouteWhy = routeSteps < 0 ? "아는 길 없음(못 본 땅)" : "",
    };
    public static void ResetForTest() { ChestErrandHook = null; ReadableForTest = true; NextPreferredChest = null; ChestPointProbeHook = null; ChestPointProbeTiles.Clear(); }
}
public sealed class SeenEnemy { public Entity entity; public ObjectID id; public float dist; }
public sealed class AIObservation
{
    public float time; public float3 pos; public int health = 100, maxHealth = 100, hunger = 80; public List<SeenEnemy> enemies = new List<SeenEnemy>();
    public static AIObservation Take(World w, Entity p, bool full, bool grid = false) => new AIObservation { pos = AIBody.PosValue };
}
public static class AIVision
{
    public static Func<float3, float2, bool> CanSeeHook;
    public static bool CanSee(float3 pos, float2 tile) => CanSeeHook != null ? CanSeeHook(pos, tile) : (Math.Abs(tile.x) <= 10 && Math.Abs(tile.y) <= 10);
}
public sealed class AIGatherTarget { public bool Ore; public string Kind = ""; public ObjectID Item; public int2 Tile; }
public sealed class AIGatherSelection { public AIGatherTarget[] Targets = Array.Empty<AIGatherTarget>(); }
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
    public static int MapRev;
    internal static AITravelRules.Cell Cell(int2 p) => new AITravelRules.Cell(p.x, p.y);
    internal static AIAreaRules.Map Areas(AITravelRules.Cell at, bool force = false) => null;
    internal static int AreaId(AIAreaRules.Area area) => 0;
    internal static AIAreaRules.Area AreaById(AIAreaRules.Map map, int id) => null;
    internal static AIExploreJudge.Look Judge(AITravelRules.Cell at) => AIExploreJudge.LookFrom(at, cell => 0);
    internal static bool KnownWalkable(int2 p) => false;
    internal static bool KnownDamageFloor(int2 p) => false;
    public static bool TryApplyTurn(World w, Entity p, AICandidate c, out string why) { why = null; return true; }
    public static int ObservedCount => 0;
    public static int ProgressBucketCount => 0;
    public static void AttachAreaSummary(List<AICandidate> cands) { }
    public static void ObserveView(World w, Entity p, bool force = false) { }
}
public static class AIObjects
{
    public static readonly HashSet<int2> BlockedForTest = new HashSet<int2>();
    public static HashSet<int2> BlockedInView(World server, Entity player, out string note)
    {
        note = "";
        return new HashSet<int2>(BlockedForTest);
    }
}
public static partial class AIEdge
{
    public static int TailAborts, TailStartCalls;
    public static readonly HashSet<int2> ShutDoorsForTest = new HashSet<int2>();
    public static int2 StandTile(World server, float3 pos) => AIBody.TileOf(pos);
    public static HashSet<int2> ShutDoorsNear(World server, int2 c, int r) => new HashSet<int2>(ShutDoorsForTest);
    public static bool StandOk(AITileReader tr, int2 n, HashSet<int2> blocked, HashSet<int2> shut)
        => tr.Walkable(n) && (blocked == null || !blocked.Contains(n)) && (shut == null || !shut.Contains(n));

    // Only the plan and observed tiles come from the fixture. The watch, recheck and consumption run in AIEdge.
    private sealed class State
    {
        public bool planSet;
        public int planVersion;
        public float breachCheckAt = -1f;
        public readonly AIBaseGuard.BreachWatch breachWatch = new AIBaseGuard.BreachWatch();
        public readonly BreachScan Scan = new BreachScan();
    }
    internal static void SetEdgeScanForTest(int plan, params (int x, int y)[] holes)
    {
        S.planSet = true;
        S.planVersion = plan;
        S.Scan.list.Clear();
        foreach (var tile in holes) S.Scan.list.Add(new Breach { tile = tile, kind = BreachKind.WallGone });
    }
    private static BreachScan BreachesNow(World server, Entity player, out BaseShape shape)
    {
        shape = null;
        return S.Scan;
    }

    public static Func<World, Entity, AISkill, bool, bool> TailStartHook;
    public static Func<World, Entity, float, (bool done, string fact)> TailTickHook;
    public static bool TailContinues(string key) => false;
    public static bool TailStart(World w, Entity p, AISkill skill, bool down) { TailStartCalls++; return TailStartHook != null && TailStartHook(w, p, skill, down); }
    public static BodyInput TailTick(World w, Entity p, float now, out bool done, out string fact)
    {
        if (TailTickHook != null) { var r = TailTickHook(w, p, now); done = r.done; fact = r.fact ?? ""; return BodyInput.Idle; }
        done = true; fact = ""; return BodyInput.Idle;
    }
    public static BodyInput TailTick(World w, Entity p, float now, out bool done, out string fact, out string factShape, out string factTarget)
    {
        var bi = TailTick(w, p, now, out done, out fact);
        factShape = fact ?? "";
        factTarget = null;
        return bi;
    }
    public static void TailAbort() => TailAborts++;
    public static void ResetTailHooksForTest() { TailStartHook = null; TailTickHook = null; }
    public static bool LastAssessedCannotCome(Entity e) => false;
}
public static class AIApproachRules
{
    public static void RowEnemies(bool hasTile, int2 tile, AIObservation o, float dangerTiles, out float dist, out bool oneHit) { dist = -1f; oneHit = false; }
    public static Action BeforeFacts;
    public static void FillStepEnemies(AIObservation o, StepFacts f, StepScriptParams p)
    {
        BeforeFacts?.Invoke();
        f.EnemyDist = o.enemies.Count == 0 ? -1f : o.enemies[0].dist;
    }
}
public static class AIMotion { public static bool AtBoundary = true; public static string Mid = ""; public static float SwingLeft; }
public static class AITeammates
{
    public static readonly List<object> Last = new List<object>();
    public static string Summary(List<object> list) => "";
    public static float HostStillSince => -1f;
    public static float HostStillSeconds(float now) => 0f;
    public static int HostStillReportSeconds(float now) => 0;
    public static void NoteHostActivity(float now) { }
    public static void ResetHostStill() { }
    public static void SampleHostStill(World server, Entity host, float3 pos, float now) { }
    public static void SampleWorldHost(World server, Entity player, float now) { }
    public static bool IsHostToken(string where) => string.IsNullOrEmpty(where) || string.Equals(where.Trim(), "host", StringComparison.OrdinalIgnoreCase) || where.Trim() == "호스트";
    public static bool IsTargetAlive(World server, Entity target)
        => server == null || !server.EntityManager.Healths.TryGetValue(target, out int hp) || hp > 0;
    public static bool IsSelf(Entity player, string where) => false;
    public static string NormalizeTargetWhere(string where) => IsHostToken(where) ? "" : where.Trim();
    public static string FollowTargetName(World server, Entity player, string where, string fallbackHostName) => IsHostToken(where) ? (fallbackHostName ?? "") : where.Trim();
    public static bool Target(World server, Entity player, string where, out Entity target, out float3 pos, out string name, out bool isAi, out bool live, out float seenAt)
    { target = Entity.Null; pos = default; name = ""; isAi = false; live = false; seenAt = -1f; return false; }
}
public sealed class AIWCapture { public double Ms, HookMs, StateMs, MemMs, TileMs; public AIWState.Frame Frame; }
public static class AIWState { public static double HookMs; public sealed class Frame { public bool Reset; } }
public sealed class AILiveWorld { public static AILiveWorld Active; public AIWCapture Capture; public double SnapMs; }
public static class AISceneLog
{
    public static bool On;
    public static void ObservationCost(double ms) { }
}
public static partial class AIBrain
{
    internal static DigExploreFact DigExploreSummary(World server, Entity player) => DigExploreFact.Inactive;
    public static bool _treeStepNext { get => S._treeStepNext; set => S._treeStepNext = value; }
    public static bool _issuePending { get => S._issuePending; set => S._issuePending = value; }
    public static string BlockNoteNow => _blockNote;
    internal static int _toolShortRed;   // the build's tool-short reduction (AIBrain.cs); R5t's facts read it
    internal static bool _nonExploreGoal;
    internal static bool _nonExploreVisible;
    internal static IReadOnlyList<string> BlockedTargetsNow => AIStallText.SplitTargets(_blockNote);
    public static int PlanDamage;   // 3차 실기 검수: the real AIBrain.PlanDamageNow reads the planned mining damage
    public static int PlanDamageNow => PlanDamage;
    internal sealed class PrepBatchStub
    {
        public int SearchCount, CapturedTileCount, WindowRadius, FarPlans;
        public long ExpandedTotal;
        public string MergeSummary() => "0/0/0/0";
    }
    internal sealed class PrepContext
    {
        public PrepBatchStub Batch;
        public AILiveWorld World;
        public int _nPlans, _nPlansCached;
        public ExpeditionQuery Query;
        public bool Trapped;
        public readonly Dictionary<long, (TunnelPlan plan, string why)> Plans = new Dictionary<long, (TunnelPlan, string)>();
    }
    private static PrepContext _building;
    private static string _prepNote => S._prepNote;
    private sealed class PrewarmMemory { public (int2 t, bool walkOnly)[] Stable = Array.Empty<(int2, bool)>(); }
    private static PrewarmMemory PrewarmFor(bool create) => null;
    private static void RememberPrewarm(Preparation job) { }
    private static void ForgetPrewarm() { }
    private static AILiveWorld ObserveWindow(World world, Entity player, float tObs, AIObservation o = null) => null;
    internal static int BuildFailedCount => S._buildFails;
    internal static string BuildFailTypeForTest => S._buildFailType;
    internal static string BuildFailFrameForTest => S._buildFailFrame;
    internal static float BuildRetryAtForTest => S._buildRetryAt;
    internal static bool StepScriptHasPendingPickForTest() => StepScriptHasPendingPick();
    internal static Exception LastBuildException => AIPlayerSpikeMod.LastError;
    internal static Func<Preparation, bool, IEnumerable<int>> PreparationStepsHookForTest;
    private static IEnumerable<int> PreparationSteps(Preparation job, bool breach)
        => PreparationStepsHookForTest != null ? PreparationStepsHookForTest(job, breach)
            : CompletePreparationSteps(job.World, job.Player, UnityEngine.Time.realtimeSinceStartup, job);
    private static void StepFoodFill(World server, Entity player, AIObservation o, List<AICandidate> cands, IEnumerable<StepRow> rows, StepFacts f, Action<bool> beforeDangerMark = null) { }
    public static int LiveDangerHpForTest = 100, LiveDangerMaxHpForTest = 100;
    public static float LiveDangerHotLeftForTest;
    public static bool LiveDangerHasHealFoodForTest;
    internal static void ReadLiveDangerInput(World server, Entity player, out int hp, out int maxHp, out float hotLeft, out bool hasHealFood)
    { hp = LiveDangerHpForTest; maxHp = LiveDangerMaxHpForTest; hotLeft = LiveDangerHotLeftForTest; hasHealFood = LiveDangerHasHealFoodForTest; }
    private static List<CombatFood> ReadLiveDangerFoods(World server, Entity player, out int hp, out int maxHp,
        out int hotPending, out float hotLeft, out bool hasHealFood)
    {
        ReadLiveDangerInput(server, player, out hp, out maxHp, out hotLeft, out hasHealFood);
        hotPending = 0;
        var foods = new List<CombatFood>();
        if (hasHealFood) foods.Add(new CombatFood { Heal = 20, Amount = 1 });
        return foods;
    }
    internal static bool HasActiveDangerAtLive(World server, Entity player, float x, float y, float now) => false;
    private static int2? EntityTile(World server, Entity e) => null;
    private static List<int2> RunningPlannedRoute(World server, Entity player, AIObservation o, AISkill cur) => null;
    public static bool Verbose;
    public static AIGoal Goal => AIGoals.Goal;
    public static void SetCombatForTest(bool on) => _inCombat = on;
    private sealed partial class State
    {
        public string _prepNote = "", _blockNote = "";
        public bool _craftExactNoWay;
        public bool _hoeShort;
        public bool _blindPending, _blindOpen;
        public string _blindNote = "";
        public float _blindOpenSince = -1f;
        public int _prepNoteGoalRev = -1;
        public List<CraftPrepEntry> _prepEntries = new List<CraftPrepEntry>();
        public IDisposable _fJob;
        public bool _fPending;
        public object _fJobCalc;
        public readonly List<string> _blockedTargets = new List<string>();
        public readonly Dictionary<string, (int x, int y)> _offerTiles = new Dictionary<string, (int, int)>();
    }
    public static void SeedPrepForTest(string note, List<CraftPrepEntry> entries, int goalRev)
    {
        S._prepNote = note ?? "";
        S._prepEntries = entries ?? new List<CraftPrepEntry>();
        S._prepNoteGoalRev = goalRev;
    }
    private static readonly DecisionsSettings Config = new DecisionsSettings();
    public sealed class PreparationChanged : Exception { public PreparationChanged(string reason = "") : base(reason) { } }
    internal static Func<World, Entity, AIObservation, string, DestApproachProbe> CraftProbeHookForTest;
    private static DestApproachProbe CraftDestApproachProbe(World server, Entity player, AIObservation o, string stickyTargetKey)
        => CraftProbeHookForTest != null ? CraftProbeHookForTest(server, player, o, stickyTargetKey) : default;
    internal static bool BuildingForTest { get => _building != null; set => _building = value ? new PrepContext() : null; }
    internal static bool IsRunningCraftWorkSkillForTest() => IsRunningCraftWorkSkill();
    internal static bool AllowChestForApproachForTest(int2 tile) => AllowChestForApproach(tile);
    internal static CraftScriptState EnsureCraftStateForTest(int goalRev)
    {
        var run = CsRun;
        if (run.St == null) run.St = new CraftScriptState(1);
        run.GoalRev = goalRev;
        return run.St;
    }
    internal static void SetBlockNoteForTest(string note) => SetBlockNote(note);
    internal static bool NeedCallForTest { get => _needCall; set => _needCall = value; }
    internal static string NeedReasonForTest { get => _needReason; set => _needReason = value; }
    internal static string TakeOthersWordsForTest = "", OthersWordsForTest = "", CraftStationNoteForTest = "", LastCraftExhaustedKeyForTest = "";
    private static string TakeOthersWords(World server, Entity player, int2 skip, long nowUnix, string head, string itemName) => TakeOthersWordsForTest;
    private static string OthersWords(World server, Entity player, bool store, int2 skip, long nowUnix, string lead, string head) => OthersWordsForTest;
    private static void CraftStationFacts(World server, Entity player, AIObservation obs, Entity e, bool b, string w, int2 tile, ObjectID memId, CraftFacts cf, string exhaustedTargetKey = null) { LastCraftExhaustedKeyForTest = exhaustedTargetKey ?? ""; cf.StationNote = CraftStationNoteForTest; }
    internal static void ResetDestApproachForTest()
    {
        _destApproach.Clear();
        _destApproachChestPin.Clear();
        _approachAreas = null;
        _approachBuiltinsRegistered = false;
        _csRuns.Clear();
        _msRuns.Clear();
        _building = null;
        _buildingJob = null;
        _r2Est.Clear();
        PreparationStepsHookForTest = null;
        SetBlockNote("");
        _issuePending = false;
        AIDetonate.Waiting = false;
        AIBase.ResetForTest();
        CraftProbeHookForTest = null;
        TakeOthersWordsForTest = "";
        OthersWordsForTest = "";
        CraftStationNoteForTest = "";
        LastCraftExhaustedKeyForTest = "";
    }
    internal static void MarkDestApproachExhaustedForTest() { if (TryGetActiveDestApproach(out var st)) AIDestApproachRules.MarkExhausted(st); }
    internal static DestApproachState ActiveDestApproachForTest() => TryGetActiveDestApproach(out var st) ? st : null;
    internal static DestApproachState DestApproachStateForTest() => GetDestApproachState();
    internal static bool HasUnguardedRangedHazardAt(World server, Entity player, float2 checkPos, float now, out string why) { why = ""; return false; }
    internal static bool HasUnguardedRangedHazardOnPath(World server, Entity player, float2 fromPos, float2 toPos, List<int2> route, float now, out string why) { why = ""; return false; }
    internal static CraftPick LastCraftDecisionForTest => CsRun.Decision;
    internal static void QueueAndApplyCraftDecisionForTest(World server, Entity player, float now, CraftPick decision, AICandidate pick = null)
    {
        var run = CsRun;
        run.IdleD = null;
        run.Pick = pick; run.Row = null; run.Decision = decision;
        run.Pending = true; run.Id = ++_reqId; run.Rev = Revision;
        CraftScriptApply(server, player, now);
    }
    internal sealed partial class Preparation : IDisposable
    {
        public bool OwnerMissing;
        public Preparation() { GoalRevision = Revision; IssueSeq = S._issueSeq; NeedReason = _needReason; }
        public World World;
        public Entity Player;
        public AIObservation Observation = new AIObservation();
        public AIObservation Observed;
        public int ObserveStage;
        public double ObserveHookMs;
        public int ObserveGc0, ObserveGc2;
        public readonly HashSet<Entity> Threats = new HashSet<Entity>();
        public List<AICandidate> Candidates = new List<AICandidate>();
        public string Trigger = "test";
        public bool Breach, Combat, Emergency, Finished;
        public int GoalRevision, ExecutionRevision, IssueSeq;
        public AISkill Running;
        public System.Diagnostics.Stopwatch Work = new System.Diagnostics.Stopwatch();
        public int Frames;
        public double MaxSliceMs, BudgetMs;
        public int SearchCount, CapturedTiles, WindowR, FarPlans, BudgetWaits, SlowSteps;
        public long Expanded;
        public string Merge = "0/0/0/0";
        public float Started, LastProgressLogAt;
        public PrepContext Context = new PrepContext();
        public string NeedReason = "";
        public int KeptChanges;
        public FarmBuildBox FarmBox;
        public MaintBuildBox MaintBox;
        public FollowHostState FollowHost;
        public IEnumerator<int> Steps;
        public bool Disposed;
        public int LastTickFrame;
        public readonly Dictionary<string, double> PhaseMs = new Dictionary<string, double>(StringComparer.Ordinal);
        public string Phase, R2Next;
        public long R2Sig = long.MinValue;
        public int R2Index;
        public (int2 t, bool walkOnly)[] PrewarmTargets;
        public int AheadHits, AheadRuns, AheadFailed, PrewarmHits, PrewarmMisses, PrewarmRuns;
        public double AheadMs, PrewarmWorkMs;
        public readonly AISiteTally Misses = new AISiteTally();
        internal AIPrepQueue.Entry Turn;
        public void Dispose()
        {
            if (Disposed) return;
            Disposed = true;
            if (Turn != null) _prepQueue.Remove(Turn);
            Steps?.Dispose();
            Steps = null;
            FarmBox = null;
            MaintBox = null;
        }
    }
    internal static Preparation StartPreparationForTest(World server, Entity player, float now, Func<Preparation, bool, IEnumerable<int>> steps)
    {
        PreparationStepsHookForTest = steps;
        var job = new Preparation(server, player, now, "test", false, false);
        S.Preparation = job;
        return job;
    }
    internal static void RunStepPreparationForTest(World server, Entity player, float now)
        => StepPreparation(server, player, now);
    internal static bool HasActivePreparationForTest => S.Preparation != null;
    internal static Preparation ActivePreparationForTest => S.Preparation;
    internal static void RunCompletePrepForTest(World server, Entity player, float now, Preparation prepared)
    {
        foreach (var _ in CompletePreparationSteps(server, player, now, prepared)) { }
    }
    internal static float RetryAtForTest { get => _retryAt; set => _retryAt = value; }
    public static DecisionsSettings Settings() => Config;
    public static string StatusText(World w, Entity p) => Goal.Text;
    public static void SeedPending() => _held = new AICandidate { kind = "mine", key = "old-held-Y" };
    public static bool HasPendingChoices => _held != null || StepScriptHasPendingPick();
    private sealed class CombatScriptRun
    {
        public AISkill SuppressGuardEndSkill;
        public Entity Held = Entity.Null;
    }
    private static readonly Dictionary<string, CombatScriptRun> _cbRuns = new Dictionary<string, CombatScriptRun>(StringComparer.Ordinal);
    private static float _noThreatSuppressUntil = -99f;
    public static readonly List<(Entity e, ObjectID id, float d)> VisibleEnemiesForTest = new List<(Entity, ObjectID, float)>();
    private static List<(Entity e, ObjectID id, float d)> EnemiesWithin(World w, Entity p, float range) => VisibleEnemiesForTest;
    internal static bool CombatScriptSuppressesHurt(float now) => now < _noThreatSuppressUntil;
    internal static void SyncCombatModeOff() => _inCombat = AICombatChoices.On;
    public static void SetCombatHeldForTest(Entity e)
    {
        string id = AIAgent.Cur?.Id ?? "";
        if (!_cbRuns.TryGetValue(id, out var r)) _cbRuns[id] = r = new CombatScriptRun();
        r.Held = e;
    }
    public static bool HasPendingGuardSuppressForTest => _cbRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r) && r.SuppressGuardEndSkill != null;
    public static void ResetPending()
    {
        _gsRuns.Clear();
        _nsRuns.Clear();
        _npWatch.Clear();
        _npNow.Clear();
        _debtPicks.Clear();
        _stRuns.Clear();
        _cbRuns.Clear();
        _cbRuns[AIAgent.Cur?.Id ?? ""] = new CombatScriptRun();
        _noThreatSuppressUntil = -99f;
        _issuePending = false;
        _seenEnemies.Clear();
        VisibleEnemiesForTest.Clear();
        Harness.World.EntityManager.Positions.Clear();
        if (S.Preparation != null) { S.Preparation.Dispose(); S.Preparation = null; }
        PreparationsForTest = 0;
    }
    public static void ApplyCandidate(AICandidate c, float now) => Apply(Harness.World, Harness.Player, now, c);
    public static void ApplyChosen(World w, Entity p, float now, string kind, string key = "")
        => Apply(w, p, now, new AICandidate { kind = kind, key = key });
    public static List<AICandidate> Surface(World w, Entity p, AIObservation o, List<AICandidate> ordinary) => InventoryChoiceSurface(w, p, o, ordinary);
    public static string RetainedExecutionReason => S.ExecutionReason;
    public static string RetainedExecutionSkillName => S.ExecutionSkillName;
    public static string RetainedNeedSkillName => S._needSkillName;
    public static bool RetainedNeedEmergency { get => S._needEmergency; set => S._needEmergency = value; }
    public static bool RetainedNeedBreach { get => S._needBreach; set => S._needBreach = value; }
    public static int RetainedExecutionRevision => S.ExecutionRevision;
    public static void ResetExecutionObservations() => AIAgent.Cur.Slots[AISlot.Brain] = new State();
}
public sealed partial class CombatScriptSkill : AISkill
{
    internal CombatSelfEnd SelfEnd;
    internal bool ThrewException;
    private CombatScriptState _st;
    public CombatScriptSkill(string key = "combat_script") { Key = key; Name = "전투 스크립트"; }
    public override bool Start(World w, Entity p, float now) => true;
    public override BodyInput Tick(World w, Entity p, float now) => default;
    private BodyInput EndSelf(CombatSelfEnd self, string reason)
    {
        SelfEnd = self;
        Status = SkillStatus.Done;
        Reason = reason ?? "";
        return default;
    }
    // a guard fight whose last act was a failed help closes: the mode off, this skill done, then what its Cleanup says about the end's call
    public void RunFailedGuardEndForTest(CombatScriptState st, string why, Entity failedFoe)
    {
        _st = st;
        EndGuardHelp(why);
        _st.GuardFailFoe = new CombatEntityKey(failedFoe.Index, failedFoe.Version);
        SuppressFailedGuardEnd();
    }
    public void SetEndForTest(SkillStatus status, SkillEnd end = SkillEnd.None, CombatSelfEnd selfEnd = CombatSelfEnd.None, string reason = "", bool threwException = false)
    {
        Status = status; End = end; SelfEnd = selfEnd; Reason = reason ?? ""; ThrewException = threwException;
    }
}
public class ProbeSkill : AISkill
{
    public int Ticks;
    public ProbeSkill(string key) { Key = key; Name = "selected mining"; }
    public override bool Start(World w, Entity p, float now) => true;
    public override BodyInput Tick(World w, Entity p, float now) { Ticks++; return new BodyInput { primary = true, slot = 1 }; }
    public void Observe(string key, string reason, bool lowerOnly = false) => ObserveOnce(key, reason, lowerOnly);
    public void DropObservationAt(int idx) => RemoveExecutionObservationAt(idx);
}
public sealed class TunnelSkill : ProbeSkill
{
    internal static (int x, int y, int r)[] ExtraAvoidZonesNowFor(World server, Entity player, int2? target)
    {
        var pos = AIBody.Pos(server, player);
        AIBrain.ReadLiveDangerInput(server, player, out int hp, out int maxHp, out float hotLeft, out bool food);
        return AIWayLayer.Memory.ActiveFledAvoidZonesForLive(AIAgent.Cur?.Id, pos.x, pos.z, UnityEngine.Time.realtimeSinceStartup,
            hp, maxHp, hotLeft, food, target.HasValue, target?.x ?? 0, target?.y ?? 0, AIMoveTacticClient.ActiveFledPushSpotIdForCurrent(UnityEngine.Time.realtimeSinceStartup));
    }
    public bool IsFastWalk;
    public bool IsDestFarWalk;
    public bool HasFarRoute => IsDestFarWalk;
    public int FarLeft;
    public int WallsMined;
    public TunnelPlan PlanNow;
    public override bool IsDigTunnel => !IsFastWalk && !IsDestFarWalk;
    public TunnelSkill(string key = "dig") : base(key) { }
    public static TunnelSkill FastWalk(Unity.Mathematics.int2 target, string what, float tolerance = 0.5f, bool allowBlockedTarget = false, bool withNavTail = true)
        => new TunnelSkill($"goto:{target.x},{target.y}") { IsFastWalk = true, Name = "걷기" };
    public static TunnelSkill DestFarWalk(List<int2> route, int2 goalTile, string what, bool avoidFled, bool exemptAvoid, bool isFrontier)
    {
        int2 end = route != null && route.Count > 0 ? route[route.Count - 1] : goalTile;
        return new TunnelSkill($"{MoveRunState.DestFarKeyHead}{end.x},{end.y}") { IsFastWalk = true, IsDestFarWalk = true, FarLeft = route?.Count ?? 0, Name = "걷기" };
    }
}
public sealed class WaitSkill : ProbeSkill { public WaitSkill() : base("wait") { Name = "기다리기"; } }
public sealed class HostWatchSkill : ProbeSkill
{
    public Entity Target { get; }
    public HostWatchSkill(Entity host, string label = null) : base("wait:host:" + host.Index) { Target = host; Name = $"기다리기({(string.IsNullOrEmpty(label) ? "호스트" : label)} 곁)"; }
}
public sealed class LookSkill : ProbeSkill { public LookSkill() : base("look") { } }
public sealed class InvSkill : ProbeSkill { public InvSkill() : base("inv") { } }
public sealed class EatSkill : ProbeSkill
{
    public bool CombatOwned;
    public bool FailedByCooldown;
    public bool Consumed;
    public EatSkill(ObjectID id, int variation = 0, bool combatOwned = false) : base($"eat:{id}") { Name = "먹기"; CombatOwned = combatOwned; }
}
public sealed class BagTidySkill : ProbeSkill
{
    public static int AutoStarts, GraveStarts;
    public static readonly Dictionary<string, int> AutoStartsByMember = new Dictionary<string, int>(StringComparer.Ordinal);
    public static readonly Dictionary<string, int> GraveStartsByMember = new Dictionary<string, int>(StringComparer.Ordinal);
    public static bool FinishImmediatelyInStart, ThrowInStart, ThrowInTick, ThrowInCleanup;
    public bool IsAuto { get; }
    private readonly bool? _knownFull;
    public bool EnteredStart { get; private set; }
    public override bool SuppressFailureReport => IsAuto;
    private bool _runningMarked;
    public BagTidySkill(int rev) : base(MoveRunState.TidyKeyHead + rev) { Name = "무덤 뒤 가방 정렬"; IsAuto = false; }
    private BagTidySkill(string name, string key, bool isAuto, bool? knownFull = null) : base(key) { Name = name; IsAuto = isAuto; _knownFull = knownFull; }
    public static BagTidySkill Auto(bool? knownFull = null) => new BagTidySkill("자동 가방 정렬", "auto_bag_tidy", true, knownFull);
    public override bool Start(World w, Entity p, float now)
    {
        EnteredStart = true;
        _runningMarked = true;
        AIBrain.NoteBagTidyStart(w, p, _knownFull);
        try
        {
            string id = AIAgent.Cur?.Id ?? "";
            if (IsAuto) { AutoStarts++; AutoStartsByMember[id] = (AutoStartsByMember.TryGetValue(id, out int n) ? n : 0) + 1; }
            else { GraveStarts++; GraveStartsByMember[id] = (GraveStartsByMember.TryGetValue(id, out int n) ? n : 0) + 1; }
            if (ThrowInStart) throw new InvalidOperationException("tidy start fault");
            if (FinishImmediatelyInStart) { Status = SkillStatus.Done; Reason = "가방 정렬 즉시 완료"; }
            return true;
        }
        catch
        {
            _runningMarked = false;
            AIBrain.NoteBagTidyEnd();
            throw;
        }
    }
    public override BodyInput Tick(World w, Entity p, float now)
    {
        if (ThrowInTick) throw new InvalidOperationException("tidy tick fault");
        return base.Tick(w, p, now);
    }
    public override void Cleanup(World w)
    {
        try
        {
            if (ThrowInCleanup) throw new InvalidOperationException("tidy sub cleanup fault");
        }
        finally
        {
            if (_runningMarked) { _runningMarked = false; AIBrain.NoteBagTidyEnd(); }
        }
    }
    public static void ResetForTest()
    {
        AutoStarts = GraveStarts = 0;
        AutoStartsByMember.Clear();
        GraveStartsByMember.Clear();
        FinishImmediatelyInStart = ThrowInStart = ThrowInTick = ThrowInCleanup = false;
    }
}
public sealed class BreakSkill : ProbeSkill { public BreakSkill() : base("break") { } public BreakSkill(string key) : base(key) { } public Entity Target; public bool IsGrave; public bool GraveRecoveryPending; public int2? SafeStand; public List<int2> ActiveWalkRoute; public override bool CanDigOrFill => true; }
public sealed class HazardStepSkill : ProbeSkill
{
    public const string NameDamageFloor = "위험 바닥 비킴";
    public const string NameContHazard = "지속 피해 비킴";
    public HazardStepSkill() : base("hazard_step") { Name = NameDamageFloor; }
    public static bool IsHazardCancelReason(string reason)
        => !string.IsNullOrEmpty(reason)
            && (reason.IndexOf(NameDamageFloor, StringComparison.Ordinal) >= 0
                || reason.IndexOf(NameContHazard, StringComparison.Ordinal) >= 0);
}
public sealed class TakeSkill : ProbeSkill { public TakeSkill(string key = "take") : base(key) { } }
public static partial class AITestSwitches
{
    public static bool Test => false;
    public static bool DetonateAuto => false;
    public static bool ReportSlim, ChestSortActive;
}
public static partial class AIMemory { public struct Station { public ObjectID id; public int2 tile; } public static string LastFrontierSearch => ""; public static int SeenCount => 0; public static string Ago(long unix) => ""; public static void Observe(World w, Entity p, float now, bool force = false) { } }
public static class Harness
{
    public static readonly List<string> Trace = new List<string>();
    public static readonly World World = new World();
    public static readonly Entity Player = new Entity();
    public static void Reset()
    {
        UnityEngine.Time.frameCount++;   // a scene starts in a frame of its own (one member's report is built in a frame)
        if (AIAgent.Cur != null) AIBrain.CancelPendingChoices("fixture reset");
        AIAgent.Cur = new AIAgent(); AIBody.Current = null; AIBody.Stops = 0; AIBody.KeepTailStops = 0; AIBody.Bag.Clear(); AIInventory.MovedForTake = 0;
        AIBody.SlotObjects.Clear();
        AIBody.ResetTail(); AIBody.StartSkillCalls = 0; AIEdge.TailAborts = AIEdge.TailStartCalls = 0; AIEdge.ResetTailHooksForTest(); AIBrain.ResetPending();
        AIBed.ResetForTest(); AIActions.ResetForTest(); AIInventory.ScriptUseRowHook = null; AIInventory.CarriedBagFullHook = null; AIInventory.RecipientVisibleHook = null; AIInventory.LastResultText = "";
        AIInventory.ResetChestPointForTest();
        AIBody.BagHasRoomForHook = null; RootPull.GoalBagFullHook = null;
        AIInventoryBulk.ResetForTest(); BagTidySkill.ResetForTest();
        AIBrain.ResetGatherHooksForTest();
        AIBrain.ResetCraftScriptForTest();
        AIBrain.ResetExecutionObservations();
        AIToolFacts.MissingFor = null; AIToolFacts.MissingCalls = 0; AIToolFacts.MiningShortGross = 0;
        AIPlanner.EndReports = AIPlanner.Replans = 0;
        AIPlanner.Cur = new AIPlanner.State(); AIPlayerSpikeMod.WorldId = "test";
        AIPlayerSpikeMod.HostCommandSeq = 0; AIPlayerSpikeMod.ErrorCount = 0; AIPlayerSpikeMod.OnLog = null;
        AITestControl.Held = AITestControl.UpperOff = AITestControl.ReturnHoldsReport = false;
        AITestSwitches.ReportSlim = AITestSwitches.ChestSortActive = false;
        AIMotion.AtBoundary = true;
        AIApproachRules.BeforeFacts = null;
        AIPlayerSpikeMod.ErrorReplies = 0;
        AIPlayerSpikeMod.LastErrorReply = null;
        AIPlayerSpikeMod.LastError = null;
        AIDetonate.LockedForTest = null;
        AIRecords.Writer = AIRecordWriter.Inline;
        AIGoalCountSources.CurrentForTest = false;
        AIVitals.ResetForTest();
        AIExperience.ResetForTest();
        AIMaintenance.ResetForTest();
        AIFirstRepair.ResetForTest();
        AIBasePlan.ResetForTest();
        AIShare.ResetForTest();
        AIFarm.ResetForTest();
        AIFarmSeedFetch.ResetForTest();
        AIFarmSeedGround.ResetForTest();
        AIApproach.ResetForTest();
        AICraft.ResetForTest();
        AIBasePlanPlace.ResetForTest();
        AITravel.MapRev = 0;
        AIVision.CanSeeHook = null;
        AIGrave.Visible.Clear();
        AIDetonate.Locked = false;
        AIBrain.ResetFarmScriptForTest();
        AIBrain.ResetMaintenanceScriptForTest();
        AIBrain.ResetMoveScriptForTest();
        AIBrain.ResetDestApproachForTest();
        AIPlanner.ResetRecheckForTest();
        AIInventory.FloorLeftForTest = null;
        AIInventory.DropProgress = null;
        AIInventory.NamedChestWhereForTest = null;
        AIInventory.NamedChestTileForTest = default;
        AIInventory.TestSlots.Clear();
        AICook.CookNoteForTest = "";
        AICook.CookLeftForTest = 0f;
        AISmelt.ApproachBlockFactForTest = "";
        AIPlaceGoal.ApproachBlockFactForTest = ""; AIPlaceGoal.PlacingDone = false; AIPlaceGoal.OnEndContents = null; AIPlaceGoal.EvaluateGotoTargetHook = null;
        AICombatChoices.On = false;
        AIPlanner.ResetTransport();
        AIGathering.LimitBlock = null;
        AIGoalFeatures.Done = false; AIGoalFeatures.TargetLost = false; AIGoalFeatures.TargetLostWhy = "ore:TinOre@159,47 — 지금 보이는 칸에 그 광석이 없음"; AIGoalFeatures.TargetLostKind = StepWhy.WrongWhere; AIGoalFeatures.TargetLostItems = null; AIGoalFeatures.TryEndTargetLostCalls = 0; AIGoalFeatures.StallNoteText = "no accessible facility"; AISmelt.Unused = null; Trace.Clear(); UnityEngine.Time.realtimeSinceStartup = 0;
        AILife.ResetForTest(); AIPlaceGoal.NoChoiceTextValue = ""; AIPlaceGoal.NoChoiceValue = PlaceNoChoiceFact.Empty;
        AIInventoryMenu.ResetForTest();
        PugDatabase.ResetForTest();
    }
}

// TEST ONLY /ai hold gate (ae09acf AITestControl): never held in these offline checks
public static class AITestControl { public static bool Held, UpperOff, ReturnHoldsReport; }

public static class AIMiningData
{
    public static int OwnedLevel;
    public static void EnsureOreToolTierCatalog(World server) { }
    public static int BestOwnedMiningToolLevel(World server, Entity player) => OwnedLevel;
}

internal sealed class ReportFacts
{
    public int OwnedMiningToolLevel;
    public IReadOnlyList<EventRecord> TakenEvents;
    public ReportFailuresFacts TakenFailures;
    public ReportEventsFacts EventsFacts;
    public ReportChatFacts ChatFacts;
    public GoalFacts Goal;
    public ReportGearFacts Gear;
    public List<ExpeditionLimitFact> PreparedExpeditionLimits;
    public bool PlanShortActiveOwnsGoal;
    public Dictionary<string, int> PlanShortCurrentMissing;
    public ReportObsFacts Obs;
    public float NowT;
    public long LastAnsweredTimelineSeq;
    public bool Slim;
    public int[] MaintRepairSlots;
    public ReportFailRefSnapshot FailRefs;
}

internal sealed class BuiltReport
{
    public CoopNoticeBatch CoopShown;
    public int ReportId;
    public string ReportJson;
    public long Unix;
    public long TimelineSeqAtGather;
    public ReportEventsFacts EventsFacts;
    public ReportChatFacts ChatFacts;
    public int SentChestHostGen;
    public int DownGoalGenSnapshot;
    public bool BuiltHeld;
    public string BuiltHeldSource;
    public float BuiltHeldAt;
    public bool BuiltPaused;
    public string BuiltPauseSource;
    public int BuiltPauseIndex;
    public float BuiltPausedAt;
    public string MaintOptSigNext;
    public bool FarmFixNotesTaken;
    public bool FirstRepairCarried;
    public bool HasMainBase;
    public int MainBaseX, MainBaseY, MainBaseMoveVer;
    public GoalFacts Goal;
    public ReportGearFacts Gear;
    public ReportStockFacts Stock;
    public ReportVitalsFacts Vitals;
    public ReportWorldFacts World;
    public ReportObsFacts Obs;
    public FourZoneExposure Exposure;
    public bool TeamSucceeded;
}

public static class AIPlanReport
{
    public static string GearLine(World server, Entity player) => "";
    internal static readonly AIBuildLap Lap = new AIBuildLap();
    // Offline Gather -> Render sequence mirroring AIReportGather.Run -> AIPlanReport.Render for the six observation/prep fields.
    // Production code executes for AIExpedition, AIGoals, AIBrain.Peek*, AIReportObsGather, AIReportObs, AIMaintenanceRules.LastResultUse,
    // AILife and AIReportGear.MaintenanceObservationField. The station observation comes from AIMaintenance fixtures.
    internal static BuiltReport BuildReport(World server, Entity player, string trigger, out int reportId)
    {
        reportId = ++AIPlanner.Cur._reportId;
        if (trigger == "action_replan") AIPlanner.Replans++; else AIPlanner.EndReports++;
        AIPlanner.BeforeBuildReportHook?.Invoke(reportId);
        AIExpedition.Sent(reportId);
        AILife.OnGoalChanged();
        AIExpedition.PrepareReport();
        var preparedLimits = AIExpedition.CopyActiveLimits();
        var gearFacts = AIMaintenance.GatherMaintenanceForTest();
        Harness.Trace.Add("report " + trigger + " " + AIExpedition.Report());
        var takenFailures = AIPlanner.TakeAlertsForReportForTest(reportId);
        var coopAlerts = AIPlanner.TakeCoopAlerts(server, AIAgent.Cur?.Id, UnityEngine.Time.realtimeSinceStartup,
            out var coop, out var notices);
        var taken = AIPlanner.TakeEventsForReport();
        string meId = AIAgent.Cur?.Id ?? "";
        var farmNotes = AIBasePlan.FarmFixNotesTake(meId);
        string maintNextSig = AIMaintenance.PeekOptionsSigForTest();
        bool firstRepairCarried = AIFirstRepair.ReportGatherForTest(meId, reportId, UnityEngine.Time.realtimeSinceStartup);
        bool tidyAsked = AIPlanner.BagTidyGatherForTest(trigger, reportId);
        int chestGen = AIPlanner.Cur._chestHostGen;
        int downGen = AIPlanner.Cur.DownGoalGen;
        var plan = AIPlanner.Cur.Plan;
        bool builtHeld = plan.IsHeld;
        string builtHeldSource = builtHeld ? plan.Held.Source : null;
        float builtHeldAt = builtHeld ? plan.Held.At : 0f;
        bool builtPaused = plan.Paused != null;
        string builtPauseSource = builtPaused ? plan.Source : null;
        int builtPauseIndex = builtPaused ? plan.Index : -1;
        float builtPausedAt = builtPaused ? AIPlanner.Cur._pausedAt : 0f;
        var curGoal = AIGoals.Goal;
        bool curReal = curGoal != null && curGoal.IsReal;
        var goalFacts = GoalFacts.CloneSnapshot(new GoalFacts
        {
            NowT = UnityEngine.Time.realtimeSinceStartup,
            Unix = AIPlanner.UnixNowForTest,
            Real = curReal,
            Source = curReal ? (curGoal.source ?? "") : "",
            Text = curReal ? (curGoal.Text ?? "") : "",
            By = !curReal ? "none" : (curGoal.source == "host" ? "host" : "me"),
            StartTime = curReal ? curGoal.startTime : 0f,
            Count = curReal ? curGoal.count : 0,
            MaxCount = curReal ? curGoal.maxCount : -1,
            MaxOrder = curReal ? curGoal.maxOrder : -1,
            Mode = curReal ? (curGoal.mode ?? "") : "",
            Where = curReal ? (curGoal.where ?? "") : "",
            Note = curReal ? curGoal.note : null,
            Do = curReal ? (AIGoalKinds.Of(curGoal.kind)?.WireName ?? "") : "",
            Item = curGoal != null && curGoal.item != ObjectID.None ? curGoal.item.ToString() : "",
            Second = curGoal != null ? (curGoal.second ?? "") : "",
            Plan = AIPlanner.Cur.Plan,
            Dropped = AIPlanner.Cur.PlanDrop,
            Orders = AIPlanner.Cur.Orders,
            LastDecision = AIPlanner.Cur.LastDecision,
            LastEnd = AIPlanner.LastEndForTest,
            EndedInInterval = AIPlanner.Cur.EndedInInterval,
            SuppressedEndSeqs = AIPlanner.Cur.SuppressedEndSeqs,
            FullRejected = AIPlanner.Cur._fullRejected,
        });
        var rf = new ReportFacts
        {
            TakenEvents = taken,
            TakenFailures = takenFailures,
            Goal = goalFacts,
            Gear = gearFacts,
            PreparedExpeditionLimits = preparedLimits,
            NowT = UnityEngine.Time.realtimeSinceStartup,
            Slim = AITestSwitches.ReportSlim,
        };
        var gathered = AIPlanner.EventsFactsGather(rf);
        rf.EventsFacts = gathered.EventsFacts;
        rf.ChatFacts = gathered.ChatFacts;
        rf.Obs = AIReportObsGather.ObsFactsGather(server, player, rf);
        long nowUnix = AIPlanner.UnixNowForTest;
        var stockFacts = new ReportStockFacts { AsOfUnix = nowUnix };
        if (coop.Count > 0) stockFacts.Team = new TeamFacts(coop: coop);
        var vitalsFacts = new ReportVitalsFacts { Unix = nowUnix, NowT = rf.NowT };
        var worldFacts = new ReportWorldFacts { Unix = nowUnix };
        BagTidyDraft tidyDraft = null;
        if (tidyAsked)
        {
            var gear = new GearFacts { Me = "Claude", Members = new List<string> { "Claude" } };
            gear.Pieces.Add(new GearPiece { Item = "CopperSword", Kind = "MeleeWeapon", At = GearAt.Bag, Owner = gear.Me, Slot = 4, Amount = 95, Max = 100 });
            var draft = AIReportGear.SelectUnusedGear(gear, _ => true);
            tidyDraft = new BagTidyDraft { UnusedGear = draft };
            rf.Gear ??= new ReportGearFacts();
            rf.Gear.UnusedGear = new UnusedGearSnapshot
            {
                Facts = draft.Facts, KindOrder = draft.KindOrder, KeptByKind = draft.KeptByKind,
                CutByKind = draft.CutByKind, AskedKeys = draft.AskedKeys
            };
        }
        var rendered = AIReportFourZone.Render(new FourZoneInput
        {
            Trigger = trigger,
            Slim = rf.Slim,
            Unix = nowUnix,
            NowT = rf.NowT,
            LastAnsweredTimelineSeq = AIPlanner.Cur.LastAnsweredTimelineSeq,
            Goal = rf.Goal,
            Gear = rf.Gear,
            Stock = stockFacts,
            Vitals = vitalsFacts,
            World = worldFacts,
            Events = rf.EventsFacts,
            Chat = rf.ChatFacts,
            Obs = rf.Obs ?? ReportObsFacts.Empty,
            CoopAlerts = coopAlerts,
            Me = MeBodyFacts.Empty,
            BagTidyDraft = tidyDraft,
            BagLockText = AIPlanner.BagLockText(),
            ChatNameOf = id => id,
            Esc = EscOf,
        });
        var built = new BuiltReport
        {
            ReportId = reportId,
            ReportJson = rendered.ReportJson,
            Unix = nowUnix,
            TimelineSeqAtGather = AITimelineSeq.Current(),
            EventsFacts = rf.EventsFacts,
            ChatFacts = rf.ChatFacts,
            SentChestHostGen = chestGen,
            DownGoalGenSnapshot = downGen,
            BuiltHeld = builtHeld,
            BuiltHeldSource = builtHeldSource,
            BuiltHeldAt = builtHeldAt,
            BuiltPaused = builtPaused,
            BuiltPauseSource = builtPauseSource,
            BuiltPauseIndex = builtPauseIndex,
            BuiltPausedAt = builtPausedAt,
            MaintOptSigNext = maintNextSig,
            FarmFixNotesTaken = farmNotes != null && farmNotes.Count > 0,
            FirstRepairCarried = firstRepairCarried,
            HasMainBase = AIBase.BasesLoaded(AIPlayerSpikeMod.WorldId),
            MainBaseX = AIBase.WorldBase().set ? AIBase.WorldBase().x : 0,
            MainBaseY = AIBase.WorldBase().set ? AIBase.WorldBase().y : 0,
            MainBaseMoveVer = AIBase.MainMoveVersion,
            Goal = rf.Goal,
            Gear = rf.Gear,
            Stock = stockFacts,
            Vitals = vitalsFacts,
            World = worldFacts,
            Obs = rf.Obs,
            Exposure = rendered.Exposure,
            TeamSucceeded = rendered.Team.Succeeded,
            CoopShown = rendered.Team.Succeeded ? CoopNoticeTracker.Shown(notices, rendered.Team.CoopShown, coopAlerts) : null,
        };
        AIPlanner.AfterBuildReportHook?.Invoke(reportId);
        return built;
    }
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

public sealed class AIWalkStep
{
    public SkillEnd FailCode;
    public WalkFailWords Words(string lead, string tail = "", string leadShape = null, string tailShape = null, string leadTarget = null, string tailTarget = null)
        => WalkFailWords.Of(lead, "", null, null, tail, NavFail.None, null, leadShape, "", null, tailShape, leadTarget ?? tailTarget);
}

public static class AIBossHunt
{
    public static bool IsHuntActive() => false;
    public static bool IsHuntTarget(ObjectID bossId, float3 bossPos) => false;
    public static void NotifyBossRetreat(ObjectID bossId, float3 bossPos, string why, StepWhy kind = StepWhy.BossDefeat) { }
    public static void NotifyBossKilled(ObjectID bossId, float3 bossPos) { }
    public static void NoteBossSeenAlive(ObjectID bossId, float3 pos) { }
    public static void CheckKillDuringDown(ObjectID bossId, float3 bossPos) { }
    public static string CheckForm(PlanStep s) => s == null ? "hunt 단계가 비어 있음" : null;
    public static string CheckForm(PlanStep s, out StepWhy failKind) { failKind = StepWhy.None; return CheckForm(s); }
    public static string CheckGoal(World server, Entity player, string item, string where) => null;
    public static string CheckGoal(World server, Entity player, string item, string where, out StepWhy failKind) { failKind = StepWhy.None; return CheckGoal(server, player, item, where); }
    public static bool ParseHostArgs(string[] parts, out string bossItem, out string where, out string usageErr)
    {
        bossItem = parts != null && parts.Length > 3 ? parts[3] : null;
        where = parts != null && parts.Length > 4 ? parts[4] : null;
        usageErr = null;
        return bossItem != null;
    }
    public static void OnGoalSet(World server, Entity player, AIGoal g) { }
    public static ObjectID PeekCurrentBossId() => ObjectID.None;
    public static void NoteGoalEnded(AIGoal endedGoal, string outcome, string why, int goalRev, ObjectID bossIdOverride = ObjectID.None, bool hasExplicitBossId = false) { }
    public static bool TryEndStalled(World server, Entity player, float now, out string why) { why = null; return false; }
    public static bool TryEndStalled(World server, Entity player, float now, out string why, out StepWhy kind) { why = null; kind = StepWhy.None; return false; }
    public static bool TryTarget(out int2 dest, out string label) { dest = default; label = ""; return false; }
    public static List<AICandidate> Candidates(World server, Entity player, AIObservation o, string curKey) => new List<AICandidate>();
    public static bool GoalDone(World server, Entity player, out string note) { note = null; return false; }
    public static string StallNote(World server, Entity player) => "";
}
public static class AICombatBossRead
{
    public static bool HasActiveCombatBossNear(World server, float3 mePos) => false;
}
public static class AICombatExperience
{
    public static void ResetCurrent() { }
}
public static class AIContinuousHazard
{
    public static Func<int, int, bool> TileHazardousHook;
    public static bool IsPointInHazard(World server, float2 pos, object tr = null, bool useNonCombatRadius = true, bool checkWallOcclusion = true) => false;
    public static bool IsTileDamageFloor(object tr, int tx, int ty) => false;
    public static bool TryReadTileDamageFloorKind(object tr, int tx, int ty, out string kind, out int tickDmg) { kind = ""; tickDmg = 0; return false; }
    public static bool IsTileHazardous(World server, AITileReader tr, int tx, int ty) => TileHazardousHook != null && TileHazardousHook(tx, ty);
}
// the tool facts of a blocked step (AIToolFacts.cs reads the game data): fixed words here
internal static class AIToolFacts
{
    internal static int MiningShortGross;   // the planned damage the words are made with (0: below any wall)
    internal static string MiningShort(World w, Entity p, int needRed, out List<string> related, out int haveGross) { related = new List<string>(); haveGross = MiningShortGross; return "지금 가진 캐는 도구로 못 캠"; }
    // the game data's answer for a kind (null: none made now — the kind's name and nothing related)
    internal static Func<ToolKind, (string words, string id)> MissingFor;
    internal static int MissingCalls;
    internal static string Missing(World w, Entity p, ToolKind k, out List<string> related, bool head = true)
    {
        MissingCalls++;
        related = new List<string>();
        var a = MissingFor?.Invoke(k);
        if (a == null || a.Value.id == null) return AIToolPick.KindWord(k) + " 없음";
        related.Add(a.Value.id);
        return (head ? AIToolPick.KindWord(k) + " 없음 — " : "") + a.Value.words;
    }
}
