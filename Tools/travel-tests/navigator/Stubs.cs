using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Pug.UnityExtensions { }
namespace PugTilemap
{
    public enum TileType { none, ground, wall, bigRoot, water, pit }
    public struct TileCD { public int tileset; public TileType tileType; }
}
namespace Unity.Collections
{
    public enum Allocator { Temp }
    public struct NativeList<T> : IDisposable where T : struct
    {
        public NativeList(Allocator a) { }
        public int Length => 0;
        public T this[int i] => default;
        public void Dispose() { }
    }
}
namespace Unity.Transforms { public struct LocalTransform { public Unity.Mathematics.float3 Position; } }
namespace Unity.Entities
{
    public class World { public bool IsCreated = true; public EntityManager EntityManager = new EntityManager(); }
    public struct ComponentType { public Type Type; public static ComponentType ReadOnly<T>() => new ComponentType { Type = typeof(T) }; }
    public struct EntityQuery : IDisposable
    {
        public static bool Physics;   // an empty physics world is there: every probe is clear
        public int CalculateEntityCount() => Physics ? 1 : 0;
        public T GetSingleton<T>() => default;
        public void Dispose() { }
    }
    public struct Entity
    {
        public int Index, Version;
        public static Entity Null => default;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index && a.Version == b.Version;
        public static bool operator !=(Entity a, Entity b) => !(a == b);
        public override bool Equals(object o) => o is Entity e && e == this;
        public override int GetHashCode() => unchecked(Index * 397 ^ Version);
    }
    public class EntityManager
    {
        public bool Exists(Entity e) => true;
        public bool HasComponent<T>(Entity e) => typeof(T) == typeof(Unity.Transforms.LocalTransform);
        public bool IsComponentEnabled<T>(Entity e) => HasComponent<T>(e);
        public T GetComponentData<T>(Entity e) => default;
        public void SetComponentData<T>(Entity e, T v) { }
        public void AddComponentData<T>(Entity e, T v) { }
        public void AddComponent<T>(Entity e) { }
        public Entity CreateEntity() => default;
        public void DestroyEntity(Entity e) { }
        public EntityQuery CreateEntityQuery(params ComponentType[] types) => default;
        public DynamicBuffer<T> AddBuffer<T>(Entity e) => new DynamicBuffer<T>();
        public DynamicBuffer<T> GetBuffer<T>(Entity e, bool readOnly) => new DynamicBuffer<T>();
    }
    public class DynamicBuffer<T> { private readonly List<T> list = new List<T>(); public int Length => list.Count; public T this[int i] => list[i]; public void Add(T v) => list.Add(v); }
}
namespace UnityEngine
{
    public static class Time
    {
        private static float _t;
        private static int _frame = 1;
        public static float realtimeSinceStartup { get => _t; set { _t = value; _frame++; } }
        public static int frameCount { get => _frame; set => _frame = value; }
    }
    public static class JsonUtility
    {
        static readonly System.Text.Json.JsonSerializerOptions Options = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
        public static T FromJson<T>(string s) => System.Text.Json.JsonSerializer.Deserialize<T>(s, Options);
        public static string ToJson<T>(T o) => System.Text.Json.JsonSerializer.Serialize(o, Options);
    }
}

public enum ObjectID { None = 0 }
public struct ObjectDataCD { public ObjectID objectID; public int variation; }
public struct PlayerGhost { }
public struct EnemyCD { }
public struct PickUpItemCD { }
public struct EntityDestroyedCD { }
public struct HealthCD { public int health; }
public sealed class StepResult { }
public enum MoveHalt { None, Gone, NavFail, DarkEdge, SideNone, SideMany, ArrivedNothing, Lost, DarkWay, Fork, Loop, DeadEnd, Relost }
public static class MoveRunState
{
    public static string ExKeyOf(string kind, string key, int tx, int ty) => kind == "explore" || kind == "travel_turn" ? "exit:" + tx + "," + ty : key ?? "";
    public static string RunExitKey(string runKey)
    {
        if (string.IsNullOrEmpty(runKey)) return null;
        int i = runKey.LastIndexOf(':');
        if (i < 0) return null;
        var sp = runKey.Substring(i + 1).Split(',');
        return sp.Length == 2 && int.TryParse(sp[0], out int x) && int.TryParse(sp[1], out int y) ? ExKeyOf("explore", runKey, x, y) : null;
    }
}

internal static class AISlot { public const int Travel = 20; }
public sealed class AIAgent
{
    public static AIAgent Cur = new AIAgent("a"); public readonly string Id;
    public AIAgent(string id) { Id = id; }
    internal readonly object[] Slots = new object[21];
    internal T Get<T>(int slot) where T : class, new() => (T)(Slots[slot] ?? (Slots[slot] = new T()));
}
public static class AIBody
{
    public static Unity.Mathematics.float3 Position; public static AISkill Current; public const float WalkSpeed = 5f;
    public static int UseAsked, UseDone;
    public static int NextUseId => UseAsked + 1;
    public static readonly Dictionary<int, string> DroppedUses = new Dictionary<int, string>();
    public static string UseDroppedWhy(int n) => DroppedUses.TryGetValue(n, out var why) ? why : "";
    public static string UseDroppedWhyShape(int n) => UseDroppedWhy(n);
    public static DoorPassState DoorObsStep;
    public static Unity.Mathematics.int2 DoorObsDoor;
    public static bool DoorObsOpen;
    public static int DoorObsClearCount, DoorObsIgnoredClearCount;
    public static Unity.Mathematics.float2 DirTo(Unity.Mathematics.float3 p, Unity.Mathematics.float2 target) => Unity.Mathematics.math.normalizesafe(target - p.xz);
    public static string HandNote(Unity.Entities.World w, Unity.Entities.Entity e) => "";
    public static void NoteDoorStep(DoorPassState step, Unity.Mathematics.int2 door, bool open)
    {
        DoorObsStep = step; DoorObsDoor = door; DoorObsOpen = open;
    }
    public static void ClearDoorObs(DoorPassState expected)
    {
        if (expected == null) { DoorObsIgnoredClearCount++; return; }
        if (!ReferenceEquals(DoorObsStep, expected)) { DoorObsIgnoredClearCount++; return; }
        DoorObsStep = null; DoorObsOpen = false; DoorObsClearCount++;
    }
    public static void ForceClearDoorObs() { DoorObsStep = null; DoorObsOpen = false; DoorObsClearCount++; }
    private sealed class DoorSuppressState { public Unity.Mathematics.int2? Tile; public bool Active; }
    private static readonly Dictionary<string, DoorSuppressState> _doorSuppressByAgent = new Dictionary<string, DoorSuppressState>(StringComparer.Ordinal);
    private static DoorSuppressState SuppressState
    {
        get
        {
            string id = AIAgent.Cur?.Id ?? "";
            if (!_doorSuppressByAgent.TryGetValue(id, out var st)) _doorSuppressByAgent[id] = st = new DoorSuppressState();
            return st;
        }
    }
    public static Unity.Mathematics.int2? SuppressedOwnDoor { get => SuppressState.Tile; set => SuppressState.Tile = value; }
    public static bool SuppressedOwnDoorActive { get => SuppressState.Active; set => SuppressState.Active = value; }
    public static bool HasOwnDoorTrackSuppression => SuppressState.Tile.HasValue;
    public static void SetSuppressOwnDoorTrack(Unity.Mathematics.int2 tile) { var st = SuppressState; st.Tile = tile; st.Active = true; }
    public static void ReleaseSuppressOwnDoorTrack() { SuppressState.Active = false; }
    public static bool IsOwnDoorTrackSuppressed(Unity.Mathematics.int2 tileOfPos, Unity.Mathematics.int2 standTile)
    {
        var st = SuppressState;
        if (!st.Tile.HasValue) return false;
        var sup = st.Tile.Value;
        if (Unity.Mathematics.math.all(tileOfPos == sup) || Unity.Mathematics.math.all(standTile == sup)) return true;
        if (!st.Active) st.Tile = null;
        return false;
    }
    public static void ResetDoorSuppressAll() => _doorSuppressByAgent.Clear();
    public static int DoorUseCancelledCount;
    public static void CancelDoorUsePress(string why, float now) { DoorUseCancelledCount++; }
    public static void ResetDoorHarness()
    {
        UseAsked = 0; UseDone = 0; DroppedUses.Clear();
        DoorObsStep = null; DoorObsDoor = default; DoorObsOpen = false;
        DoorObsClearCount = 0; DoorObsIgnoredClearCount = 0;
    }
    public static Unity.Mathematics.float3 Pos(Unity.Entities.World w, Unity.Entities.Entity p) => Position;
    public static Unity.Mathematics.int2 TileOf(Unity.Mathematics.float3 p) => new Unity.Mathematics.int2((int)Math.Round(p.x), (int)Math.Round(p.z));
}
// The shared path worker: a search gets SpotCells cells as it begins, then FrameCells at each Frame.
internal static class AIBodyPlans
{
    public static int SpotCells = int.MaxValue, FrameCells = int.MaxValue, Begun, Cancelled;
    private static readonly List<Ticket> _jobs = new List<Ticket>();
    internal sealed class Ticket
    {
        public IWalkSearch Walk; public string Site; public bool Combat, Failed, Cancelled; public string Error = "";
        public bool Done => Failed || Cancelled || Walk.Done;
    }
    internal static Ticket Begin(string site, IWalkSearch walk, Unity.Mathematics.int2 start, Unity.Mathematics.int2 target, bool combat)
    {
        var t = new Ticket { Walk = walk, Site = site, Combat = combat }; Begun++;
        walk.Step(SpotCells);
        if (!t.Done) _jobs.Add(t);
        return t;
    }
    internal static void Cancel(Ticket t) { if (t == null || t.Done) return; t.Cancelled = true; Cancelled++; t.Walk.Abandon(); _jobs.Remove(t); }
    internal static void Frame() { foreach (var t in _jobs.ToArray()) if (t.Walk.Step(FrameCells)) _jobs.Remove(t); }
    internal static int Running => _jobs.Count;
    internal static void Reset() { SpotCells = FrameCells = int.MaxValue; Begun = Cancelled = 0; _jobs.Clear(); }
}
public static class AIVision
{
    public static float Half = 1f;
    public static Unity.Mathematics.float2 HalfExtents() => new Unity.Mathematics.float2(Half, Half);
    public static bool CanSee(Unity.Mathematics.float3 a, Unity.Mathematics.float2 p) => Math.Abs(a.x - p.x) <= Half && Math.Abs(a.z - p.y) <= Half;
    public static AIViewRect ViewRect(Unity.Mathematics.float3 a, Unity.Mathematics.float2 h) => AIViewRect.Of(a.xz, h);
}
public class AITileReader
{
    public static readonly HashSet<Unity.Mathematics.int2> Open = new HashSet<Unity.Mathematics.int2>();
    public struct Cell
    {
        public bool HasWall, HasRoot, HasImmune, Walkable, HasWater, HasBridge, HasDamageFloor;
        public PugTilemap.TileCD Wall, Root, Top;
    }
    public AITileReader(Unity.Entities.World w) { }
    public bool Walkable(Unity.Mathematics.int2 p) => Open.Contains(p);
    public (string tileType, int ignored) Top(Unity.Mathematics.int2 p) => (Walkable(p) ? "ground" : "wall", 0);
    public void Read(Unity.Mathematics.int2 p, out Cell c)
    {
        bool open = Walkable(p);
        c = new Cell
        {
            Walkable = open,
            HasWall = !open,
            Top = new PugTilemap.TileCD { tileType = open ? PugTilemap.TileType.ground : PugTilemap.TileType.wall },
            Wall = new PugTilemap.TileCD { tileType = PugTilemap.TileType.wall }
        };
    }
}
public sealed class BigObjectMemory { public bool Has(int x, int y) => false; public (string name, int x, int y)? At(int x, int y) => null; }
public static class AIObjects
{
    public static readonly HashSet<Unity.Mathematics.int2> Blocked = new HashSet<Unity.Mathematics.int2>();
    public static HashSet<Unity.Mathematics.int2> BlockedInView(Unity.Entities.World w, Unity.Entities.Entity p, out string note) { note = ""; var result = new HashSet<Unity.Mathematics.int2>(); foreach (var t in Blocked) if (AIVision.CanSee(AIBody.Position, t)) result.Add(t); return result; }
    public static HashSet<Unity.Mathematics.int2> BlockedStaticInView(Unity.Entities.World w, Unity.Entities.Entity p) => BlockedInView(w, p, out _);
    public static Func<Unity.Mathematics.int2, bool> Bodies;   // tiles another body stands on
    public static bool BodyNear(Unity.Entities.World w, Unity.Entities.Entity p, Unity.Mathematics.int2 t) => Bodies != null && Bodies(t);
    public static bool BodyAtTile(Unity.Entities.World w, Unity.Entities.Entity p, Unity.Mathematics.int2 t) => Bodies != null && Bodies(t);
    public static bool CritterOnly(Unity.Entities.Entity p, Unity.Mathematics.int2 t) => false;
    public static string BlockWhat(Unity.Entities.Entity p, Unity.Mathematics.int2 t, HashSet<Unity.Mathematics.int2> inView) => "object";
    public static bool ObjectAt(Unity.Entities.Entity p, Unity.Mathematics.int2 t, out ObjectID id) { id = ObjectID.None; return Blocked.Contains(t); }
    public static BigObjectMemory BigSeen(Unity.Entities.Entity p) => null;
    internal static List<AICritterWalk.Leaf> PlayerLeaves(Unity.Entities.EntityManager em, Unity.Entities.Entity p) => null;
}
public static class AIFrameProf
{
    public struct Scope : IDisposable { public void Dispose() { } }
    public static Scope S(string name) => default;
    public static void Add(string name, double ms) { }
    public static void Note(string msg) { }
}
public sealed class AIRecordWriterStub
{
    private long _seq;
    public bool IsDone(long seq) => true;
    public long Replace(string path, Func<TextWriter, long> write, Encoding enc, string bak = null, Action<string> onFail = null, Action done = null)
    {
        try
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var w = new StreamWriter(path, false, enc)) write(w);
        }
        catch { onFail?.Invoke(path); }
        done?.Invoke();
        return ++_seq;
    }
}
public static class AIRecords
{
    public static readonly AIRecordWriterStub Writer = new AIRecordWriterStub();
    public const double SlowNoteMs = 20.0;
    public static void WaitPath(string path, string why) { }
}
public sealed class AIReadAhead<T> where T : class
{
    public string Key, Path;
    public bool Present; public T Value; public Exception Error; public long Bytes;
    public double WriterMs, ReadMs, ParseMs;
    public static AIReadAhead<T> Start(AIRecordWriterStub writer, string key, string path, Func<string, T> parse) => null;
    public bool TryTake(AIRecordWriterStub writer, int waitMs, out double waited, out string why) { waited = 0; why = "stub"; return false; }
    public bool GaveUp => false;
    public static bool Settle(ref AIReadAhead<T> a, AIRecordWriterStub writer, out string why) { why = null; return true; }
}
public static class AIMemSql
{
    public static bool On => false;
    public static void Cell(int x, int y) { }
    public static void FlushCells(long unix) { }
    public static void ExitTaken(int x, int y, int dir, string key) { }
    public static void ExitResult(int x, int y, int dir, string key, string outcome, ExitOutcome kind, int steps, bool aborted) { }
}
public static class AIWayLayer
{
    public static class Memory
    {
        public static void BodyAt(int x, int y) { }
        public static bool ZeroStepAt(int x, int y, int dir) => false;
        public static void ZeroStep(int x, int y, int dir, (int x, int y) from, bool stood, string outcome) { }
        public static void Passed(int x, int y, int dir) { }
    }
    public static void Ended(WalkEnd e) { }
    public static Func<Unity.Mathematics.int2, ObjectID, bool> PlacedWallCloser(Unity.Entities.World w, Unity.Entities.Entity p) => null;
}
public static class AITestControl { public static bool Held; }
public static class AISceneLog { public static bool On = true; }
public static class AIWState { public static int Notes; public static void Note(string field, object key, object value, bool isSet = false) { Notes++; } public static void RequestFull(object key, string field = null, string why = null) { Notes++; } }
public static class AIMemory
{
    public static string Root = Path.Combine(Path.GetTempPath(), "ck-test-tmp", "travel-tests-" + Guid.NewGuid().ToString("N"));
    // at the process's exit: removed when the exit code is 0 and KEEP is not set, else kept and named on stderr
    static AIMemory()
    {
        AppDomain.CurrentDomain.ProcessExit += (s, e) =>
        {
            if (!Directory.Exists(Root)) return;
            if (Environment.ExitCode != 0 || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KEEP"))) { Console.Error.WriteLine("[temp kept] " + Root); return; }
            try { Directory.Delete(Root, true); } catch (Exception ex) { Console.Error.WriteLine($"[temp not removed] {Root}: {ex.Message}"); }
        };
    }
    public static string CharDir(string world) { string p = Path.Combine(Root, world, AIAgent.Cur.Id); Directory.CreateDirectory(p); return p; }
}
public static class AIPlayerSpikeMod
{
    public static string WorldId = "world";
    public static readonly List<string> Logs = new List<string>();
    public static void Log(string s) { Logs.Add(s); }
    public static void LogError(string s, Exception e) { throw new Exception(s, e); }
}
public enum GoalKind { None, Explore, Gather, Home, Goto, Follow }
public static class AITeammates
{
    public static bool Host(Unity.Entities.World server, Unity.Entities.Entity player, out Unity.Entities.Entity host, out Unity.Mathematics.float3 pos, out string name, out bool live, out float seenAt)
    { host = default; pos = default; name = "Host"; live = false; seenAt = 0; return false; }
}
public sealed class GoalRefFact { public string Text = ""; }
public class AIGoal { public GoalKind kind; public string Text => kind.ToString(); public GoalRefFact Ref => new GoalRefFact { Text = Text }; }
public static class AIGoals { public static AIGoal Goal => AIBrain.Goal; public static int GoalRevision; }
public static class AIBrain
{
    public const float ExecutionReviewSeconds = 2f;
    public static AIGoal Goal = new AIGoal();
    public static bool MoveScriptInCharge;
    public static List<string> Observations = new List<string>();
    public static void ObserveExecution(string s, AISkill source = null, bool notifyUpper = false, bool lowerOnly = false, bool isLifeResult = false, string obsKey = null) => Observations.Add(s);
    public static int AreaQuestions; public static void MarkAreaQuestion() => AreaQuestions++;
    public static void HostDoorLookNow(Unity.Entities.World w, Unity.Entities.Entity p) { }
}
public class AIObservation { public Unity.Mathematics.float3 pos; }
public class AICandidate
{
    public string kind, key, actionMode, desc, exploreDirection;
    public int run, exploreExit, exploreDig, exploreArea, exploreVisits;
    public bool progress, exploreEntrance, exploreUnexplored, exploreDeadEndShape;
    public int[] exploreMouth, exploreTo;
    public Unity.Mathematics.int2 tile;
}
public static class WayNotes { public static readonly (int x, int y)[] NotLooked = new (int x, int y)[0]; }
public static class AIShareBases
{
    public static bool InBaseAt(int bx, int by, int x, int y, float r)
    {
        long dx = x - bx, dy = y - by;
        return dx * dx + dy * dy <= (double)r * r;
    }
}
public static partial class AIWayRules
{
    public const int DamageFloorStepCost = 8;
}
internal static class AIMoveTacticClient
{
    internal static bool IsBreachFloorActiveForCurrent(float now) => false;
}
public static class AIExperience
{
    public static void ExitResult(int x, int y, int dir, string outcome, int steps, bool aborted) { }
    public static void ExitResult(int x, int y, int dir, string outcome, ExitOutcome kind, int steps, bool aborted) { }
}
