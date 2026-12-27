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
namespace Unity.Collections { }
namespace Unity.Physics { }
namespace Unity.Transforms { public struct LocalTransform { public Unity.Mathematics.float3 Position; } }
namespace Unity.Entities
{
    public struct Entity { }
    public class EntityManager
    {
        public bool Exists(Entity e) => true;
        public bool HasComponent<T>(Entity e) => typeof(T) == typeof(Unity.Transforms.LocalTransform);
        public T GetComponentData<T>(Entity e) => default;
    }
    public class World { public EntityManager EntityManager = new EntityManager(); }
}
namespace Unity.Mathematics
{
    public struct bool2 { public bool x, y; public bool2(bool a, bool b) { x = a; y = b; } }
    public struct int2 : IEquatable<int2>
    {
        public int x, y; public int2(int a, int b) { x = a; y = b; }
        public bool Equals(int2 p) => x == p.x && y == p.y; public override bool Equals(object o) => o is int2 p && Equals(p); public override int GetHashCode() => unchecked(x * 397 ^ y);
        public static bool2 operator ==(int2 a, int2 b) => new bool2(a.x == b.x, a.y == b.y);
        public static bool2 operator !=(int2 a, int2 b) => new bool2(a.x != b.x, a.y != b.y);
        public static int2 operator +(int2 a, int2 b) => new int2(a.x + b.x, a.y + b.y);
        public static implicit operator float2(int2 p) => new float2(p.x, p.y);
    }
    public struct float2 { public float x, y; public float2(float a, float b) { x = a; y = b; } public static float2 zero => new float2(); public static float2 operator -(float2 a, float2 b) => new float2(a.x - b.x, a.y - b.y); }
    public struct float3 { public float x, y, z; public float3(float a, float b, float c) { x = a; y = b; z = c; } public float2 xz => new float2(x, z); }
    public static class math
    {
        public static bool all(bool2 b) => b.x && b.y;
        public static float distance(float2 a, float2 b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));
        public static float max(float a, float b) => Math.Max(a, b);
        public static float abs(float a) => Math.Abs(a);
        public static float2 abs(float2 a) => new float2(Math.Abs(a.x), Math.Abs(a.y));
        public static float ceil(float a) => (float)Math.Ceiling(a);
        public static float floor(float a) => (float)Math.Floor(a);
    }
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

public struct HealthCD { public int health; }
public sealed class StepResult { }
public sealed class BigObjectMemory { public bool Has(int x, int y) => false; public (string name, int x, int y)? At(int x, int y) => null; }
public enum MoveHalt { None, Gone, NavFail, DarkEdge, SideNone, SideMany, ArrivedNothing, Lost, DarkWay, Fork, Loop, DeadEnd, Relost }
public static class MoveRunState
{
    public static string HaltWords(MoveHalt h) => h.ToString();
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
    public static Unity.Mathematics.float3 Pos(Unity.Entities.World w, Unity.Entities.Entity p) => Position;
    public static Unity.Mathematics.int2 TileOf(Unity.Mathematics.float3 p) => new Unity.Mathematics.int2((int)Math.Round(p.x), (int)Math.Round(p.z));
}
public static class AIVision
{
    public static float Half = 1f, HalfY = -1f;
    public static Unity.Mathematics.float2 HalfExtents() => new Unity.Mathematics.float2(Half, HalfY < 0 ? Half : HalfY);
    public static bool CanSee(Unity.Mathematics.float3 a, Unity.Mathematics.float2 p) => Math.Abs(a.x - p.x) <= Half && Math.Abs(a.z - p.y) <= (HalfY < 0 ? Half : HalfY);
    public static AIViewRect ViewRect(Unity.Mathematics.float3 a, Unity.Mathematics.float2 h) => AIViewRect.Of(a.xz, h);
}
public class AITileReader
{
    public static readonly HashSet<Unity.Mathematics.int2> Open = new HashSet<Unity.Mathematics.int2>();
    public static readonly Dictionary<Unity.Mathematics.int2, int> WallTilesets = new Dictionary<Unity.Mathematics.int2, int>();
    public static readonly Dictionary<Unity.Mathematics.int2, int> RootTilesets = new Dictionary<Unity.Mathematics.int2, int>();
    public static readonly HashSet<Unity.Mathematics.int2> OverGroundTiles = new HashSet<Unity.Mathematics.int2>();
    public static readonly HashSet<Unity.Mathematics.int2> ImmuneTiles = new HashSet<Unity.Mathematics.int2>();
    public static Action<Unity.Mathematics.int2> OnRead;
    public struct Cell
    {
        public bool HasWall, HasRoot, HasImmune, Walkable, HasWater, HasBridge;
        public PugTilemap.TileCD Wall, Root, Top;
    }
    public AITileReader(Unity.Entities.World w) { }
    public bool Walkable(Unity.Mathematics.int2 p) => Open.Contains(p);
    public (string tileType, int ignored) Top(Unity.Mathematics.int2 p) => (Walkable(p) ? "ground" : "wall", 0);
    public void Read(Unity.Mathematics.int2 p, out Cell c)
    {
        OnRead?.Invoke(p);
        bool imm = ImmuneTiles.Contains(p);
        if (RootTilesets.TryGetValue(p, out int rts))
        {
            c = new Cell
            {
                HasRoot = true,
                HasImmune = imm,
                Root = new PugTilemap.TileCD { tileset = rts, tileType = PugTilemap.TileType.bigRoot },
                Top = new PugTilemap.TileCD { tileset = rts, tileType = PugTilemap.TileType.bigRoot }
            };
            return;
        }
        bool open = Walkable(p);
        int wts = WallTilesets.TryGetValue(p, out int ts) ? ts : 0;
        bool og = open && OverGroundTiles.Contains(p);
        c = new Cell
        {
            Walkable = open,
            HasWall = !open,
            HasImmune = imm,
            HasWater = og,
            Top = new PugTilemap.TileCD { tileType = open ? PugTilemap.TileType.ground : PugTilemap.TileType.wall },
            Wall = new PugTilemap.TileCD { tileset = wts, tileType = PugTilemap.TileType.wall }
        };
    }
}
public static class AIObjects
{
    public static readonly HashSet<Unity.Mathematics.int2> Blocked = new HashSet<Unity.Mathematics.int2>();
    public static readonly HashSet<Unity.Mathematics.int2> Critters = new HashSet<Unity.Mathematics.int2>();
    public static HashSet<Unity.Mathematics.int2> BlockedInView(Unity.Entities.World w, Unity.Entities.Entity p, out string note) { note = ""; var result = new HashSet<Unity.Mathematics.int2>(); foreach (var t in Blocked) if (AIVision.CanSee(AIBody.Position, t)) result.Add(t); return result; }
    public static HashSet<Unity.Mathematics.int2> BlockedStaticInView(Unity.Entities.World w, Unity.Entities.Entity p) { var result = new HashSet<Unity.Mathematics.int2>(); foreach (var t in Blocked) if (!Critters.Contains(t) && AIVision.CanSee(AIBody.Position, t)) result.Add(t); return result; }
    public static bool CritterOnly(Unity.Entities.Entity p, Unity.Mathematics.int2 t) => Critters.Contains(t);
    public static BigObjectMemory BigSeen(Unity.Entities.Entity p) => null;
    public static string BlockWhat(Unity.Entities.Entity p, Unity.Mathematics.int2 t, HashSet<Unity.Mathematics.int2> inView) => "object";
}
public static class AIEdge
{
    public static bool IsWalkDoorTile(Unity.Mathematics.int2 p) => false;
    public static bool PassDoorTile(Unity.Mathematics.int2 p) => IsWalkDoorTile(p);
    public static Unity.Mathematics.int2 StandTile(Unity.Entities.World w, Unity.Mathematics.float3 p) => AIBody.TileOf(p);
    public static int PlanMutationVer => 0;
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
    private long _seq, _done;
    public int ReplaceCalls;
    public bool DeferDone;
    public Func<string, Func<string>, Action<string>, bool> InterceptReplace;
    public bool IsDone(long seq) => _done >= seq;
    public void MarkAllDone() => _done = _seq;
    public long Replace(string path, string text, Encoding enc, Action onDone = null, Action<string> onFail = null)
        => Replace(path, () => text, enc, onDone, onFail);
    public long Replace(string path, Func<string> makeText, Encoding enc, Action onDone = null, Action<string> onFail = null)
    {
        ReplaceCalls++;
        long s = ++_seq;
        if (InterceptReplace != null && InterceptReplace(path, makeText, onFail))
        {
            if (!DeferDone) _done = s;
            return s;
        }
        try
        {
            string text = makeText();
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, text, enc);
            if (!DeferDone) _done = s;
            onDone?.Invoke();
        }
        catch
        {
            if (!DeferDone) _done = s;
            onFail?.Invoke(path);
        }
        return s;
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
        private static readonly Dictionary<(string agent, string world, int gx, int gy, int dir), (int fx, int fy, float at)> _zero = new Dictionary<(string, string, int, int, int), (int, int, float)>();
        private static string AgentId => AIAgent.Cur?.Id ?? "";
        private static string WorldKey => AIPlayerSpikeMod.WorldId ?? "";
        public static void BodyAt(int x, int y)
        {
            string a = AgentId, w = WorldKey;
            var drop = new List<(string, string, int, int, int)>();
            foreach (var kv in _zero) if (kv.Key.agent == a && kv.Key.world == w && (kv.Value.fx != x || kv.Value.fy != y)) drop.Add(kv.Key);
            foreach (var k in drop) _zero.Remove(k);
        }
        public static bool ZeroStepAt(int x, int y, int dir)
        {
            var key = (AgentId, WorldKey, x, y, dir);
            if (!_zero.TryGetValue(key, out var rec)) return false;
            if (UnityEngine.Time.realtimeSinceStartup - rec.at > 120f) { _zero.Remove(key); return false; }
            return true;
        }
        public static void ZeroStep(int x, int y, int dir, (int x, int y) from, bool stood, string outcome)
        {
            var key = (AgentId, WorldKey, x, y, dir);
            if (stood) _zero[key] = (from.x, from.y, UnityEngine.Time.realtimeSinceStartup);
            else _zero.Remove(key);
        }
        public static void Passed(int x, int y, int dir) => _zero.Remove((AgentId, WorldKey, x, y, dir));
    }
    public static void Ended(WalkEnd e) { }
}
public static class AITestControl { public static bool Held; }
public static class AISceneLog { public static bool On = true; }
public static class AIWState { public static int Notes; public static void Note(string field, object key, object value, bool isSet = false) { Notes++; } public static void RequestFull(object agent, string field) { } }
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
    public static void Log(string s) { }
    public static void LogError(string s, Exception e) { throw new Exception(s, e); }
}
public enum GoalKind { None, Explore, Gather, Home, Goto, Follow, Grave, Farm, Maintenance, Place, Smelt, Cook, Craft, Hunt }
public static class AITeammates
{
    public static (float x, float z, bool live)? HostAt;
    public static bool Host(Unity.Entities.World server, Unity.Entities.Entity player, out Unity.Entities.Entity host, out Unity.Mathematics.float3 pos, out string name, out bool live, out float seenAt)
    { host = default; name = "Host"; seenAt = 0; live = HostAt?.live ?? false; pos = HostAt == null ? default : new Unity.Mathematics.float3(HostAt.Value.x, 0, HostAt.Value.z); return HostAt != null; }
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
}
public class AIObservation { public Unity.Mathematics.float3 pos; }
public class AICandidate
{
    public string kind, key, actionMode, exploreDirection;
    public int run, exploreExit, exploreDig, exploreArea, exploreVisits;
    public bool progress, exploreEntrance, exploreUnexplored, exploreDeadEndShape;
    public int[] exploreMouth, exploreTo;
    public Unity.Mathematics.int2 tile;
}
// Physical movement boundary only. The runtime corridor/turn and observed-map code are linked above.
public sealed class AIWalkStep
{
    public static void ClearFailedDoorCache() { }
    public static void ClearFailedDoorCacheFor(string agentId) { }
    private Unity.Mathematics.int2 target; private float tolerance; public static bool TestStuck;
    public bool Active { get; private set; }
    public bool HoldsDoor;
    public string FailReason = "", Mode = "fixture-physical-input", FailKey = ""; public int StuckCount, Replans; public SkillEnd FailCode;
    public NoWayFacts NoWay;
    public NavFail NavFail;
    public List<Unity.Mathematics.int2> PathTiles = new List<Unity.Mathematics.int2>();
    public void Start(Unity.Entities.World w, Unity.Entities.Entity p, Unity.Mathematics.int2 t, float tol, float now, StallPolicy stall = default) { target = t; tolerance = tol; Active = true; }
    public void Retarget(Unity.Entities.World w, Unity.Mathematics.int2 t, float now) { target = t; }
    public void Stop() { Active = false; }
    public WalkFailWords Words(string lead, string tail = "", string leadShape = null, string tailShape = null, string leadTarget = null, string tailTarget = null)
        => WalkFailWords.Of(lead, FailReason, NoWay?.KeyWords, NoWay?.VisibleHead, tail, NavFail, NoWay, leadShape, FailReason, NoWay?.KeyWords, tailShape, leadTarget ?? tailTarget);
    public WalkStatus Step(Unity.Entities.World w, Unity.Entities.Entity p, float now, out BodyInput input, bool? arriveNow = null, bool bypassDoorWait = false, int holdSlot = -1, Func<bool> directOk = null, Unity.Mathematics.float2 directDir = default)
    {
        input = new BodyInput { slot = holdSlot };
        if (TestStuck) return WalkStatus.Arrived;
        float dx = target.x - AIBody.Position.x, dz = target.y - AIBody.Position.z;
        if (arriveNow == true || Math.Abs(dx) + Math.Abs(dz) <= tolerance) return WalkStatus.Arrived;
        var at = AIBody.TileOf(AIBody.Position); var step = Next(at, target); float tx = step.HasValue ? step.Value.x : target.x, tz = step.HasValue ? step.Value.y : target.y;
        float mx = tx - AIBody.Position.x, mz = tz - AIBody.Position.z;
        input.move = new Unity.Mathematics.float2(Math.Max(-0.5f, Math.Min(0.5f, mx)), Math.Max(-0.5f, Math.Min(0.5f, mz)));
        return WalkStatus.Moving;
    }
    private static Unity.Mathematics.int2? Next(Unity.Mathematics.int2 from, Unity.Mathematics.int2 to)
    {
        if (from.Equals(to) || !AITileReader.Open.Contains(to) || !AITileReader.Open.Contains(from)) return null;
        var prev = new Dictionary<Unity.Mathematics.int2, Unity.Mathematics.int2>(); var q = new Queue<Unity.Mathematics.int2>(); q.Enqueue(from); prev[from] = from;
        while (q.Count > 0) { var c = q.Dequeue(); if (c.Equals(to)) break; foreach (var d in new[] { new Unity.Mathematics.int2(1, 0), new Unity.Mathematics.int2(-1, 0), new Unity.Mathematics.int2(0, 1), new Unity.Mathematics.int2(0, -1) }) { var n = new Unity.Mathematics.int2(c.x + d.x, c.y + d.y); if (AITileReader.Open.Contains(n) && !AIObjects.Blocked.Contains(n) && !prev.ContainsKey(n)) { prev[n] = c; q.Enqueue(n); } } }
        if (!prev.ContainsKey(to)) return null; var s = to; while (!prev[s].Equals(from)) s = prev[s];
        float ox = Math.Abs(AIBody.Position.x - from.x), oz = Math.Abs(AIBody.Position.z - from.y);
        if (ox > 0.05f && s.y != from.y || oz > 0.05f && s.x != from.x) return from;
        return s;
    }
}
public enum WalkTargetKind { None = 0, Chest = 1, Maintenance = 2, CookPot = 3, CraftStation = 4 }
public static class AIFieldChoices
{
    public static bool IsCombat(string kind, string key) => kind == "attack" || kind == "flee";
}
public enum CombatFleeCause { None }
public sealed partial class AIWayMemory
{
    internal string _say = "";
    internal object _saySpot;
    public bool LastGate;
    static bool IsFarmTileReason(WayReason w) => false;
    void DropDanger() { }
}
public readonly struct ChestWay
{
    public readonly bool NoWay;
    public readonly long AtUnix;
    public readonly bool HasFrom; public readonly int FromX, FromY;
    public readonly string Why;
    public readonly bool ToolSeal;
    public readonly int NeedDamage;
    public readonly int TestedDamage;
    public readonly string SealedBy;
    public ChestWay(bool noWay, long atUnix, bool hasFrom, int fromX, int fromY, string why,
        bool toolSeal = false, int needDamage = 0, int testedDamage = -1, string sealedBy = null)
    { NoWay = noWay; AtUnix = atUnix; HasFrom = hasFrom; FromX = fromX; FromY = fromY; Why = why ?? ""; ToolSeal = toolSeal; NeedDamage = needDamage; TestedDamage = testedDamage; SealedBy = sealedBy ?? ""; }
}
public static class AIExperience
{
    public static void ExitResult(int x, int y, int dir, string outcome, int steps, bool aborted) { }
    public static void ExitResult(int x, int y, int dir, string outcome, ExitOutcome kind, int steps, bool aborted) { }
}
