// AIObjects.Compute and ComputeForCurrentFrame run on stand-in entities, against their code of 2318bf894 (Old below: new sets and lists
// every time) over the same moving scenes. The game's own reads (the colliders' leaves, the entity queries, AIObservation.TakeImpl) are
// not here.
using System;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ObjectsReuseTests
{
    public static void Run()
    {
        const string f = "AIObjects.cs", cls = "AIObjects";
        string shared = string.Concat(new[] { "UnderMargin", "_frame", "_staticFrame", "_what", "_critterOnly", "_bigSeen", "_breakFrame" }.Select(x => RoslynScene.Field(f, cls, x)))
            + RoslynScene.Method(f, cls, "BigSeen") + RoslynScene.Method(f, cls, "EntKey");
        string now = string.Concat(new[] { "_solidWork", "_seenIdsWork", "_bigWork" }.Select(x => RoslynScene.Field(f, cls, x)))
            + RoslynScene.Method(f, cls, "Room") + RoslynScene.Method(f, cls, "ComputeForCurrentFrame") + RoslynScene.Method(f, cls, "Compute");
        var scene = RoslynScene.Compile("ObjectsReuseScene", Stage + "namespace ObjectsReuseScene\n{\n"
            + Side.Replace("SIDE", "ObjNow").Replace("//BODY", shared + now) + Side.Replace("SIDE", "ObjOld").Replace("//BODY", shared + Old) + "}\n").GetType("ObjectsReuseScene.Scene");
        T Call<T>(string name, params object[] args)
        {
            try { return (T)scene.GetMethod(name).Invoke(null, args); }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }
        string diff = Call<string>("Compare", 200);
        Program.Check(diff == "", $"ORU1. 200 frames, two members and a planning read between them: the blocked tiles and their order, the static ones, the breakables, the objects' names, the critter tiles, the large objects remembered and the note are those of 2318bf894; the results of the frames before stay as they were {diff}");
        Program.Check(Call<bool>("SeenAll"), "ORU2. those frames had every case: " + Call<string>("Seen"));
        long n = Call<long>("Bytes", true), o = Call<long>("Bytes", false);
        Program.Check(o - n >= 15_000, $"ORU3. one read of 200 objects in view: {n} B, {o} B in 2318bf894 (the stand-ins' own arrays in both)");
    }

    const string Stage = @"
using System;
using System.Collections.Generic;
using System.Text;
using Unity.Mathematics;
using Random = System.Random;

namespace ObjectsReuseScene
{
    public enum Allocator { Temp }
    public enum ObjectID { None, TheCore, Pot, Crate, Root, Firefly, Boulder, Brute }
    public enum ObjectType { None, PlaceablePrefab }
    public struct NativeArray<T> : IDisposable
    {
        readonly T[] _a;
        public NativeArray(T[] a) { _a = a; }
        public int Length => _a.Length;
        public T this[int i] => _a[i];
        public void Dispose() { }
    }
    public struct Entity : IEquatable<Entity>
    {
        public int Index, Version;
        public bool Equals(Entity e) => Index == e.Index && Version == e.Version;
        public override bool Equals(object x) => x is Entity e && Equals(e);
        public override int GetHashCode() => Index;
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }
    public struct LocalTransform { public float3 Position; }
    public struct ObjectDataCD { public ObjectID objectID; public int variation; }
    public struct HealthCD { public int health; }
    public struct DamageReductionCD { public int reduction; }
    public struct EnemyCD { } public struct CritterCD { } public struct RootCD { } public struct DestructibleObjectCD { } public struct DoorCD { }
    public struct GateCD { } public struct PlantCD { } public struct GrowingCD { } public struct CanCraftObjectsBuffer { }
    // of the stand-ins only: a body the player does not bump into, an enemy that stands still, a critter the player walks through
    public struct Trigger { } public struct Still { } public struct Through { }

    public sealed class Row { public Entity E; public readonly Dictionary<Type, object> Data = new Dictionary<Type, object>(); }
    public sealed class EntityManager
    {
        public readonly Dictionary<int, Row> Rows = new Dictionary<int, Row>();
        public readonly List<Entity> Order = new List<Entity>();
        public bool HasComponent<T>(Entity e) => Rows[e.Index].Data.ContainsKey(typeof(T));
        public bool HasBuffer<T>(Entity e) => HasComponent<T>(e);
        public T GetComponentData<T>(Entity e) => (T)Rows[e.Index].Data[typeof(T)];
    }
    public sealed class EntityQuery
    {
        public EntityManager Em;
        public NativeArray<Entity> ToEntityArray(Allocator a) => new NativeArray<Entity>(Em.Order.ToArray());
        public NativeArray<T> ToComponentDataArray<T>(Allocator a) { var r = new T[Em.Order.Count]; for (int i = 0; i < r.Length; i++) r[i] = Em.GetComponentData<T>(Em.Order[i]); return new NativeArray<T>(r); }
    }
    public sealed class World { public readonly EntityManager EntityManager = new EntityManager(); public EntityQuery Query; }
    public static class Time { public static int frameCount; }
    public static class AIVision { public static bool CanSee(float3 me, float2 p) => math.abs(p.x - me.x) <= 15f && math.abs(p.y - me.z) <= 9f; }
    public static class AIBody
    {
        public static readonly Dictionary<Entity, float3> At = new Dictionary<Entity, float3>();
        public static float3 Pos(World w, Entity e) => At[e];
        public static int2 TileOf(float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z));
    }
    public sealed class ObjectInfo { public int2 prefabTileSize; public ObjectType objectType; }
    public static class PugDatabase
    {
        static readonly Dictionary<ObjectID, ObjectInfo> _infos = new Dictionary<ObjectID, ObjectInfo>
        {
            [ObjectID.TheCore] = new ObjectInfo { prefabTileSize = new int2(3, 3) }, [ObjectID.Pot] = new ObjectInfo { prefabTileSize = new int2(1, 1) },
            [ObjectID.Crate] = new ObjectInfo { prefabTileSize = new int2(1, 1), objectType = ObjectType.PlaceablePrefab }, [ObjectID.Root] = new ObjectInfo { prefabTileSize = new int2(2, 1) },
            [ObjectID.Firefly] = new ObjectInfo { prefabTileSize = new int2(1, 1) }, [ObjectID.Boulder] = new ObjectInfo { prefabTileSize = new int2(2, 2) },
        };
        public static ObjectInfo GetObjectInfo(ObjectID id, int variation) => _infos.TryGetValue(id, out var i) ? i : null;
    }

    public static class Scene
    {
        static World _w; static Random _r; static int _next;
        static readonly Entity[] _members = { new Entity { Index = 1, Version = 1 }, new Entity { Index = 2, Version = 1 } };
        static int _big, _break, _critters, _under, _pressed, _gone, _none;
        public static string Seen() => $""large objects {_big}, breakables {_break}, critter tiles {_critters}, under the member {_under}, pressed against {_pressed}, large ones seen before and out of view {_gone}, a read without breakables {_none}"";
        public static bool SeenAll() => _big > 0 && _break > 0 && _critters > 0 && _under > 0 && _pressed > 0 && _gone > 0 && _none > 0;

        static void Add(float spread)
        {
            var id = (ObjectID)(1 + _r.Next(7)); var row = new Row { E = new Entity { Index = _next, Version = 1 + _next % 3 } }; _next++;
            void Put<T>(T v) => row.Data[typeof(T)] = v;
            Put(new ObjectDataCD { objectID = id, variation = _r.Next(3) });
            Put(new LocalTransform { Position = new float3((float)(_r.NextDouble() * 2 - 1) * spread, 0f, (float)(_r.NextDouble() * 2 - 1) * spread * 0.6f) });
            if (_r.Next(3) > 0) Put(new HealthCD { health = _r.Next(40) });
            if (_r.Next(3) == 0) Put(new DamageReductionCD { reduction = _r.Next(60) });
            if (id == ObjectID.Root) Put(new RootCD());
            if (id == ObjectID.Pot || id == ObjectID.Crate) Put(new DestructibleObjectCD());
            if (id == ObjectID.Firefly) { Put(new CritterCD()); if (_r.Next(2) == 0) Put(new Through()); }
            if (id == ObjectID.Brute) { Put(new EnemyCD()); if (_r.Next(2) == 0) Put(new Still()); }
            if (_r.Next(8) == 0) Put(new Trigger());
            if (_r.Next(12) == 0) Put(new PlantCD());
            _w.EntityManager.Rows[row.E.Index] = row; _w.EntityManager.Order.Add(row.E);
        }
        static void Start(int seed, int objects, float spread)
        {
            _r = new Random(seed); _next = 10; _w = new World(); _w.Query = new EntityQuery { Em = _w.EntityManager };
            foreach (var m in _members) { _w.EntityManager.Rows[m.Index] = new Row { E = m }; AIBody.At[m] = default; }
            for (int i = 0; i < objects; i++) Add(spread);
        }

        static string Text(HashSet<int2> s) { var sb = new StringBuilder(); foreach (var t in s) sb.Append(t.x).Append(',').Append(t.y).Append(' '); return sb.ToString(); }

        public static string Compare(int frames)
        {
            Start(1227, 160, 26f);
            var before = new Queue<(HashSet<int2> set, string text)>();
            for (int k = 0; k < frames; k++)
            {
                Time.frameCount++;
                var order = _w.EntityManager.Order;
                for (int i = 0; i < 12; i++) { int at = _r.Next(order.Count); _w.EntityManager.Rows.Remove(order[at].Index); order.RemoveAt(at); Add(26f); }
                foreach (var m in _members)
                {
                    AIBody.At[m] = new float3((float)(_r.NextDouble() * 2 - 1) * 14f, 0f, (float)(_r.NextDouble() * 2 - 1) * 8f);
                    if (_r.Next(2) == 0) { var on = _w.EntityManager.GetComponentData<LocalTransform>(order[_r.Next(order.Count)]).Position; AIBody.At[m] = on + new float3((float)_r.NextDouble() * 0.9f, 0f, 0f); }
                }
                foreach (var m in _members)
                {
                    string now = ObjNow.Look(_w, m, out var walk, out var still), old = ObjOld.Look(_w, m, out var oldWalk, out _);
                    if (now != old) return At(k, now, old);
                    bool with = _r.Next(2) == 0; if (!with) _none++;
                    var from = AIBody.At[m] + new float3(_r.Next(-9, 10), 0f, _r.Next(-5, 6));
                    string nowAt = ObjNow.LookAt(_w, m, from, with, out var planned), oldAt = ObjOld.LookAt(_w, m, from, with, out _);
                    if (nowAt != oldAt) return At(k, nowAt, oldAt);
                    if (ObjNow.Look(_w, m, out var again, out _) != now || !ReferenceEquals(again, walk)) return $""(frame {k}: the frame's own result changed after a planning read)"";
                    foreach (var s in new[] { walk, still, planned }) before.Enqueue((s, Text(s)));
                    if (now.Contains("", large: "")) _big++;
                    if (!ReferenceEquals(walk, still)) _under++;
                    if (now.Contains(""pressed against"")) _pressed++;
                    ObjNow.Count(m, ref _break, ref _critters, ref _gone);
                }
                while (before.Count > 24) before.Dequeue();
                foreach (var b in before) if (Text(b.set) != b.text) return $""(frame {k}: a result handed out before changed)"";
            }
            return """";
        }
        static string At(int k, string now, string old)
        {
            int i = 0; while (i < now.Length && i < old.Length && now[i] == old[i]) i++;
            return $""(frame {k}, char {i}: now '{now.Substring(i, Math.Min(80, now.Length - i))}' old '{old.Substring(i, Math.Min(80, old.Length - i))}')"";
        }

        public static long Bytes(bool now)
        {
            Start(5, 200, 13f);
            long best = long.MaxValue;
            for (int k = 0; k < 8; k++)
            {
                Time.frameCount++;
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                if (now) ObjNow.Read(_w, _members[0]); else ObjOld.Read(_w, _members[0]);
                best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - b0);
            }
            return best;
        }
    }
}
";

    // one side: the code under comparison, what it asks of the game, and its results as text
    const string Side = @"
    public static class SIDE
    {
//BODY
        public struct Breakable { public Entity e; public ObjectID id; public int hp, red, span; }
        static EntityQuery BlockedQueryOf(World w) => w.Query;
        static bool IsDestroyed(EntityManager em, Entity e) => false;
        static bool IsImmobileEnemy(EntityManager em, Entity e) => em.HasComponent<Still>(e);
        static List<AICritterWalk.Leaf> Leaves(EntityManager em, Entity e) => null;
        static bool ObjectBlocksPlayer(EntityManager em, List<AICritterWalk.Leaf> leaves, Entity e, ObjectDataCD od) => !em.HasComponent<Trigger>(e);
        static bool CritterOpen(EntityManager em, Entity player, Entity e, ObjectID kind) => em.HasComponent<Through>(e);
        static void FootprintOf(EntityManager em, Entity e, float3 pos, ObjectInfo info, out int2 baseT, out int2 size)
        {
            size = info != null ? info.prefabTileSize : new int2(1, 1);
            baseT = AIBody.TileOf(pos);
        }

        static void Tiles(StringBuilder sb, string name, IEnumerable<int2> tiles) { sb.Append(name); foreach (var t in tiles) sb.Append(t.x).Append(',').Append(t.y).Append(' '); }
        static void Breaks(StringBuilder sb, Dictionary<int2, Breakable> b) { sb.Append("" breaks ""); foreach (var kv in b) sb.Append($""{kv.Key.x},{kv.Key.y}={kv.Value.e.Index}/{kv.Value.id}/{kv.Value.hp}/{kv.Value.red}/{kv.Value.span} ""); }
        public static void Read(World w, Entity m) => ComputeForCurrentFrame(w, m, out _, out _, out _);
        public static string Look(World w, Entity m, out HashSet<int2> walk, out HashSet<int2> still)
        {
            ComputeForCurrentFrame(w, m, out walk, out still, out string note);
            var sb = new StringBuilder(note);
            Tiles(sb, "" walk "", walk); Tiles(sb, "" static "", still); Tiles(sb, "" critters "", _critterOnly[m]); Breaks(sb, _breakFrame[m]);
            sb.Append("" what ""); foreach (var kv in _what[m]) sb.Append($""{kv.Key.x},{kv.Key.y}={kv.Value} "");
            sb.Append("" large ""); var big = BigSeen(m);
            for (int x = -30; x <= 30; x++) for (int y = -20; y <= 20; y++) { var o = big.At(x, y); if (o.HasValue) sb.Append($""{x},{y}={o.Value.id}/{o.Value.name} ""); }
            return sb.ToString();
        }
        public static string LookAt(World w, Entity m, float3 from, bool breakables, out HashSet<int2> walk)
        {
            var b = breakables ? new Dictionary<int2, Breakable>() : null;
            walk = Compute(w, m, from, false, out string note, b, out var still);
            var sb = new StringBuilder(note);
            Tiles(sb, "" walk "", walk); Tiles(sb, "" static "", still); if (b != null) Breaks(sb, b);
            return sb.ToString();
        }
        public static void Count(Entity m, ref int breaks, ref int critters, ref int gone)
        {
            breaks += _breakFrame[m].Count; critters += _critterOnly[m].Count;
            var big = BigSeen(m); var me = AIBody.At[m];
            for (int x = -30; x <= 30; x++) for (int y = -20; y <= 20; y++) if (big.Has(x, y) && !AIVision.CanSee(me, new float2(x, y))) gone++;
        }
    }
";

    // ComputeForCurrentFrame and Compute as they were at 2318bf894
    const string Old = @"
    private static void ComputeForCurrentFrame(World server, Entity player, out HashSet<int2> walkSet, out HashSet<int2> staticSet, out string note)
    {
        int frame = Time.frameCount;
        float3 me = AIBody.Pos(server, player);
        int2 meTile = AIBody.TileOf(me);
        if (_frame.TryGetValue(player, out var fc) && fc.frame == frame && math.all(fc.me == meTile) && math.lengthsq(fc.mePos - me.xz) < 1e-4f
            && _staticFrame.TryGetValue(player, out var sc) && sc.frame == frame && math.all(sc.me == meTile))
        {
            walkSet = fc.set;
            staticSet = sc.set;
            note = fc.note;
            return;
        }
        var brk = new Dictionary<int2, Breakable>();
        walkSet = Compute(server, player, me, true, out note, brk, out staticSet);
        _frame[player] = (frame, meTile, me.xz, walkSet, note);
        _staticFrame[player] = (frame, meTile, staticSet);
        _breakFrame[player] = brk;
    }

    private static HashSet<int2> Compute(World server, Entity player, float3 me, bool remember, out string note, Dictionary<int2, Breakable> breakable, out HashSet<int2> staticSet)
    {
        var res = new HashSet<int2>();
        var what = new Dictionary<int2, ObjectID>();
        if (remember && !_what.TryGetValue(player, out what)) _what[player] = what = new Dictionary<int2, ObjectID>();
        what.Clear();
        var critters = new HashSet<int2>();
        if (remember && !_critterOnly.TryGetValue(player, out critters)) _critterOnly[player] = critters = new HashSet<int2>();
        critters.Clear(); var solid = new HashSet<int2>();
        var unbreakable = breakable != null ? new HashSet<int2>() : null;
        var em = server.EntityManager;
        int2 meT = AIBody.TileOf(me);
        var playerLeaves = Leaves(em, player);
        int n = 0, triggers = 0, underMe = 0, pressed = 0;
        var big = new List<string>(); var pressedLog = new List<string>();
        var bigMem = remember ? BigSeen(player) : new BigObjectMemory(); var seenIds = new HashSet<long>();
        var q = BlockedQueryOf(server);
        using (var ents = q.ToEntityArray(Allocator.Temp))
        using (var posArr = q.ToComponentDataArray<LocalTransform>(Allocator.Temp))
        {
            for (int i = 0; i < ents.Length; i++)
            {
                var e = ents[i];
                if (e == player || IsDestroyed(em, e)) continue;
                bool isEnemy = em.HasComponent<EnemyCD>(e);
                if (isEnemy && !IsImmobileEnemy(em, e)) continue;
                float3 p = posArr[i].Position;
                if (!AIVision.CanSee(me, p.xz)) continue;
                var od = em.GetComponentData<ObjectDataCD>(e);
                ObjectInfo info = PugDatabase.GetObjectInfo(od.objectID, od.variation) ?? PugDatabase.GetObjectInfo(od.objectID, 0);
                FootprintOf(em, e, p, info, out int2 baseT, out int2 size);
                bool critter = em.HasComponent<CritterCD>(e);
                if (!critter && !ObjectBlocksPlayer(em, playerLeaves, e, od)) { triggers++; continue; }
                bool inTile = math.all(meT >= baseT) && math.all(meT < baseT + size);
                if (inTile && !critter)
                {
                    float2 lo = (float2)baseT - 0.5f, hi = (float2)(baseT + size) - 0.5f;
                    float margin = math.cmin(math.min(me.xz - lo, hi - me.xz));
                    if (margin >= UnderMargin) underMe++;
                    else
                    {
                        pressed++;
                        if (pressedLog.Count < 2) pressedLog.Add($""{od.objectID} at ({baseT.x},{baseT.y}) {size.x}x{size.y}, AI centre {margin:F2} inside its edge"");
                    }
                }
                bool critterOpen = critter && CritterOpen(em, player, e, od.objectID);
                if (breakable != null)
                {
                    int bhp = em.HasComponent<HealthCD>(e) ? em.GetComponentData<HealthCD>(e).health : 0;
                    bool natural = !isEnemy && (em.HasComponent<RootCD>(e) || em.HasComponent<DestructibleObjectCD>(e));
                    if (AIPathBreak.NaturalBreakable(info != null && info.objectType == ObjectType.PlaceablePrefab, em.HasComponent<DoorCD>(e), em.HasComponent<GateCD>(e),
                        em.HasBuffer<CanCraftObjectsBuffer>(e), critter, natural, bhp, em.HasComponent<PlantCD>(e) || em.HasComponent<GrowingCD>(e)))
                    {
                        int bred = em.HasComponent<DamageReductionCD>(e) ? em.GetComponentData<DamageReductionCD>(e).reduction : 0;
                        int span = math.max(1, math.min(size.x, size.y));
                        var entry = new Breakable { e = e, id = od.objectID, hp = bhp, red = bred, span = span };
                        for (int x = 0; x < size.x; x++) for (int y = 0; y < size.y; y++) AIPathBreak.RecordFootprint(baseT + new int2(x, y), critter, true, entry, breakable, unbreakable);
                    }
                    else
                    {
                        for (int x = 0; x < size.x; x++) for (int y = 0; y < size.y; y++) AIPathBreak.RecordFootprint(baseT + new int2(x, y), critter, false, default(Breakable), breakable, unbreakable);
                    }
                }
                AICritterWalk.Footprint(baseT, size, critter, critterOpen, od.objectID, res, critters, solid, what);
                n++;
                if (size.x * size.y > 1 && big.Count < 4) big.Add($""{od.objectID} {size.x}x{size.y} at ({baseT.x},{baseT.y})"");
                if (size.x * size.y > 1 && !critter && !isEnemy)
                {
                    long entKey = EntKey(e);
                    seenIds.Add(entKey);
                    var ft = new List<(int x, int y)>();
                    for (int x = 0; x < size.x; x++) for (int y = 0; y < size.y; y++) ft.Add((baseT.x + x, baseT.y + y));
                    bigMem.Seen(entKey, od.objectID.ToString(), p.x, p.z, ft);
                }
            }
        }
        AIPathBreak.RemoveUnbreakable(breakable, unbreakable);
        bigMem.Forget(seenIds, (x, y) => AIVision.CanSee(me, new float2(x, y)));
        note = $""objects {n} (+{triggers} trigger-only, {underMe} under the AI{(pressed > 0 ? $"", {pressed} pressed against: {string.Join(""; "", pressedLog)}"" : """")}), blocked tiles {res.Count}{(big.Count > 0 ? "", large: "" + string.Join(""; "", big) : """")}"";
        staticSet = res;
        if (underMe > 0 && res.Contains(meT))
        {
            var walkRes = new HashSet<int2>(res);
            walkRes.Remove(meT);
            return walkRes;
        }
        return res;
    }

";
}
