// 희귀 자연 채집물 검수 중요-1 (2026-11-23): the ECS and game stand-ins the cut AIMemory.ScanFinds and AIVision.CanSee
// (srccut/SrcCut.cs → obj/srccut.g.cs, namespace FindScene) run on, and the scene: a 2x2 giant mushroom just inside / just
// outside the edge of the view rectangle, scanned twice from where the AI stands — it must not be forgotten while it stands.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using FindScene.Unity.Entities;
using FindScene.Unity.Collections;
using FindScene.Unity.Transforms;

namespace FindScene.Unity.Collections
{
    public enum Allocator { Temp }
    public struct NativeArray<T> : IDisposable
    {
        private readonly T[] _a;
        public NativeArray(T[] a) { _a = a; }
        public bool IsCreated => _a != null;
        public int Length => _a.Length;
        public T this[int i] => _a[i];
        public void Dispose() { }
    }
}
namespace FindScene.Unity.Transforms { public struct LocalTransform { public float3 Position; } }
namespace FindScene.Unity.Entities
{
    public struct Entity : IEquatable<Entity>
    {
        public int Index;
        public bool Equals(Entity o) => Index == o.Index;
        public override bool Equals(object o) => o is Entity e && Equals(e);
        public override int GetHashCode() => Index;
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }
    public sealed class ComponentType { public Type T; public static ComponentType ReadOnly<X>() => new ComponentType { T = typeof(X) }; }
    public sealed class EntityQueryDesc { public ComponentType[] All = new ComponentType[0], None = new ComponentType[0]; }
    public sealed class EntityQuery : IDisposable
    {
        private readonly EntityManager _em; private readonly List<Entity> _rows;
        public EntityQuery(EntityManager em, List<Entity> rows) { _em = em; _rows = rows; }
        public NativeArray<T> ToComponentDataArray<T>(Allocator _) => new NativeArray<T>(_rows.Select(e => _em.GetComponentData<T>(e)).ToArray());
        public NativeArray<Entity> ToEntityArray(Allocator _) { _em.EntityArrays++; return new NativeArray<Entity>(_rows.ToArray()); }
        public void Dispose() { }
    }
    public sealed class EntityManager
    {
        private readonly List<Entity> _all = new List<Entity>();
        private readonly Dictionary<(Entity, Type), object> _data = new Dictionary<(Entity, Type), object>();
        public int EntityArrays;
        public Entity New() { var e = new Entity { Index = _all.Count + 1 }; _all.Add(e); return e; }
        public void Put<T>(Entity e, T v) => _data[(e, typeof(T))] = v;
        public void Remove(Entity e) { _all.Remove(e); }
        public bool HasComponent<T>(Entity e) => _data.ContainsKey((e, typeof(T)));
        public bool HasBuffer<T>(Entity e) => _data.ContainsKey((e, typeof(T)));
        public T GetComponentData<T>(Entity e) => (T)_data[(e, typeof(T))];
        public EntityQuery CreateEntityQuery(EntityQueryDesc d)
            => new EntityQuery(this, _all.Where(e => d.All.All(c => _data.ContainsKey((e, c.T))) && !d.None.Any(c => _data.ContainsKey((e, c.T)))).ToList());
    }
    public sealed class World { public readonly EntityManager EntityManager = new EntityManager(); }
}

namespace FindScene
{
    public enum ObjectID { None = 0, GiantMushroom = 5501, SeaShell = 5837, Mushroom = 5500 }
    public struct ObjectDataCD { public ObjectID objectID; public int variation; }
    public struct PickUpItemCD { } public struct EnemyCD { } public struct PlayerGhost { } public struct TileCD { }
    public struct PlantCD { } public struct GrowingCD { } public struct ContainedObjectsBuffer { } public struct InventoryBuffer { } public struct CanCraftObjectsBuffer { }
    public struct DoorCD { } public struct GateCD { } public struct RootCD { } public struct DestructibleObjectCD { } public struct CritterCD { }
    public sealed class ObjectInfo { public int2 prefabTileSize = new int2(1, 1), prefabCornerOffset; public bool centerIsAtEntityPosition; }
    public static class PugDatabase
    {
        public static readonly Dictionary<ObjectID, ObjectInfo> Infos = new Dictionary<ObjectID, ObjectInfo>();
        public static ObjectInfo GetObjectInfo(ObjectID id, int variation) => Infos.TryGetValue(id, out var i) ? i : null;
    }
    public sealed class AITileReader { }
    public static class AIFarm { public static bool IsDug(AITileReader tr, int2 t) => false; }
    public static class AIBody { internal static int2 TileOf(float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z)); }
    public static class AIPlayerSpikeMod { public static readonly List<string> Lines = new List<string>(); public static void Log(string s) => Lines.Add(s); }
    internal sealed class AIMemoryChanges
    {
        internal readonly List<(int2 tile, ObjectID kind, int2 size)> FindsSeen = new List<(int2, ObjectID, int2)>();
        internal readonly List<(int2 tile, ObjectID kind)> FindsGone = new List<(int2, ObjectID)>();
    }
    public static partial class AIVision
    {
        public static float2 Half = new float2(10, 10);
        public static float2 HalfExtents() => Half;
    }
    public static partial class AIMemory
    {
        public struct FindScanNumbers { public int scans, objects, targets; public double lastMs, maxMs, totalMs; }
        public static FindScanNumbers FindScan;
        static bool _dirty;
        static HashSet<int> FindIds() => AIRareFinds.Ids(n => Enum.TryParse(n, out ObjectID o) ? (int?)(int)o : null);
        static readonly ComponentType[] FindQueryNone = { ComponentType.ReadOnly<PickUpItemCD>(), ComponentType.ReadOnly<EnemyCD>(), ComponentType.ReadOnly<PlayerGhost>(), ComponentType.ReadOnly<TileCD>() };
        static string Ago(long unix) => "t" + unix;
        internal static void Scan(World w, Entity player, float3 pos, long unix, AIMemoryChanges ch, AIRareFindBook book) => ScanFinds(w, player, pos, unix, new AITileReader(), ch, book);
    }

    internal static class ScanTests
    {
        static void C(bool ok, string what) => Program.Check(ok, what);

        internal static void Run()
        {
            PugDatabase.Infos[ObjectID.GiantMushroom] = new ObjectInfo { prefabTileSize = new int2(2, 2) };
            PugDatabase.Infos[ObjectID.SeaShell] = new ObjectInfo();
            // the AI at the origin, view rectangle half 10 x 10. A 2x2 mushroom whose entity stands at x -10.3 (tile -10, its
            // footprint -10..-9, view point -9.5): the entity is out of view, the footprint centre in — the band of 검수 중요-1
            var r = Run(new float3(-10.3f, 0, 3.2f), ObjectID.GiantMushroom, rememberFirst: true);   // remembered from nearer, now the AI stands in the band
            C(r.seen == 2 && r.gone == 0 && r.kept && r.tile.Equals(new int2(-10, 3)),
                $"RF9 (review major-1, ScanFinds as it is) a 2x2 find whose entity is just out of view but its footprint centre in: seen on both scans, never missed [{r}]");
            // farther (view point -10.5): out of view on both counts — neither seen nor missed: still remembered
            var far = Run(new float3(-11.3f, 0, 3.2f), ObjectID.GiantMushroom, rememberFirst: true);
            C(far.seen == 0 && far.gone == 0 && far.kept, $"RF9 just past the edge: not looked at, kept [{far}]");
            // a 1x1 sea shell at the edge (entity -9.6 → tile -10, view point -10): in view, seen
            var shell = Run(new float3(-9.6f, 0, 0), ObjectID.SeaShell);
            C(shell.seen == 2 && shell.kept, $"RF9 a 1x1 find at the edge: seen [{shell}]");
            // gone in view: removed from the world while its view point is in view — forgotten on the second scan
            var gone = Run(new float3(-5f, 0, 0), ObjectID.GiantMushroom, removeAfterFirst: true, scans: 3);
            C(gone.seen == 1 && gone.gone == 1 && !gone.kept, $"RF9 a find taken away in view: missed on the next two scans, forgotten [{gone}]");
            // a target kind people placed (a container on it) and a kind not on the list: never remembered; no entity array is
            // made for a scan that matches nothing
            var w = new World(); var em = w.EntityManager; var player = em.New(); em.Put(player, new LocalTransform());
            var boxed = em.New(); em.Put(boxed, new ObjectDataCD { objectID = ObjectID.GiantMushroom }); em.Put(boxed, new LocalTransform { Position = new float3(2, 0, 2) }); em.Put(boxed, new InventoryBuffer());
            var other = em.New(); em.Put(other, new ObjectDataCD { objectID = ObjectID.Mushroom }); em.Put(other, new LocalTransform { Position = new float3(1, 0, 1) });
            var book = new AIRareFindBook(); book.BeginTick();
            AIMemory.Scan(w, player, float3.zero, 100, null, book);
            em.Remove(boxed); em.EntityArrays = 0; book.BeginTick();
            AIMemory.Scan(w, player, float3.zero, 102, null, book);
            C(book.Count == 0 && em.EntityArrays == 0, $"RF9 placed by people / not a target: not remembered; a scan without a target makes no entity array [{book.Count} {em.EntityArrays}]");
        }

        struct R { public int seen, gone; public bool kept; public int2 tile; public override string ToString() => $"seen {seen} gone {gone} kept {kept} tile {tile}"; }
        static R Run(float3 at, ObjectID id, bool rememberFirst = false, bool removeAfterFirst = false, int scans = 2)
        {
            var w = new World(); var em = w.EntityManager; var player = em.New(); em.Put(player, new LocalTransform());
            var e = em.New(); em.Put(e, new ObjectDataCD { objectID = id }); em.Put(e, new LocalTransform { Position = at });
            var book = new AIRareFindBook(); var res = new R();
            var size = PugDatabase.Infos[id].prefabTileSize;
            var bt = AIRareFinds.BaseTile(new int2((int)math.round(at.x), (int)math.round(at.z)), size, int2.zero, false);
            if (rememberFirst) { book.BeginTick(); book.Saw((int)id, bt, size, 90, out _); }
            for (int scan = 0; scan < scans; scan++)
            {
                var ch = new AIMemoryChanges();
                book.BeginTick();
                AIMemory.Scan(w, player, float3.zero, 100 + 2 * scan, ch, book);
                res.seen += ch.FindsSeen.Count; res.gone += ch.FindsGone.Count;
                if (ch.FindsSeen.Count > 0) res.tile = ch.FindsSeen[0].tile;
                if (removeAfterFirst && scan == 0) em.Remove(e);
            }
            res.kept = book.Count == 1;
            return res;
        }
    }
}
