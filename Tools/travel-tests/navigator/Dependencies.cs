using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace Unity.Physics
{
    public struct PhysicsCollider { public bool IsValid; public Blob Value; }
    public struct Blob { public Collider Value; }
    public struct Collider
    {
        public Filter GetCollisionFilter() => default;
        public CollisionResponsePolicy GetCollisionResponse(ColliderKey key) => CollisionResponsePolicy.Collide;
    }
    public struct Filter { public uint BelongsTo; }
    public struct ColliderKey { }
    public enum CollisionResponsePolicy { Collide, CollideRaiseCollisionEvents, RaiseTriggerEvents, None }
    public enum QueryInteraction { Default, IgnoreTriggers }
    public struct CollisionFilter { public uint BelongsTo, CollidesWith; public int GroupIndex; }
    public struct ColliderCastHit { public Entity Entity; public ColliderKey ColliderKey; public float Fraction; public float3 SurfaceNormal; public float3 Position; }
    public struct CollisionWorld
    {
        public bool SphereCastAll(float3 start, float radius, float3 dir, float maxDist, ref Unity.Collections.NativeList<ColliderCastHit> hits, CollisionFilter filter, QueryInteraction interaction = QueryInteraction.Default) => false;
    }
    public struct PhysicsWorldSingleton { public CollisionWorld CollisionWorld; }
}
public struct PathFindCD { public Entity startEntity, targetEntity; public uint belongsToLayer; public int2 targetPosition, searchRadius, lastCalculatedPosition; public bool blockedByCreatures, isFlying; public float pathValidTime, timer; }
public struct PathFindBfsCD { }
public struct PathFindNodeBuffer { public const int MAXIMUM_NODE_COUNT = 5; public int2 position; }

public static class AIBed
{
    public static Func<World, Entity, float3, int2?> FindStepOffTile;
}

public struct DoorFact
{
    public Entity Entity;
    public ObjectID Id;
    public int2 Tile;
    public int Variation;
    public DoorKind Kind;
    public bool IsOpen;
    public bool IsPowered;
    public bool IsActivating;
    public bool IsIndestructible;
    public bool HasAutoTrigger;
    public bool CircuitInspected;
    public int2 TriggerTile;
    public float TriggerRadius;
    public string CircuitNote;
}

public static class AIDoorFacts
{
    private static readonly Dictionary<int, int2> _doorTilesByEntity = new Dictionary<int, int2>();

    private static Entity EntityFor(int2 tile)
    {
        int id = unchecked(tile.x * 73856093 ^ tile.y * 19349663) & 0x7fffffff;
        if (id == 0) id = 1;
        _doorTilesByEntity[id] = tile;
        return new Entity { Index = id, Version = 1 };
    }

    public static bool IsDoorLike(EntityManager em, Entity e)
        => e.Index != 0 && _doorTilesByEntity.TryGetValue(e.Index, out var t) && AIEdge.Doors.ContainsKey(t);

    public static bool IsDoorOpen(EntityManager em, Entity e)
        => e.Index != 0 && _doorTilesByEntity.TryGetValue(e.Index, out var t) && AIEdge.Doors.TryGetValue(t, out var d)
           && AIDoorPass.IsOpen(d.kind, d.variation, AIDoorPass.IsOpen(d.variation));

    public static bool IsDoorOpen(EntityManager em, Entity e, ObjectDataCD od) => IsDoorOpen(em, e);

    public static bool IsPassableDoor(in DoorFact d)
    {
        if (d.IsOpen) return true;
        if (d.Kind == DoorKind.Manual) return true;
        if (d.Kind == DoorKind.Auto && (d.IsActivating || d.IsPowered || d.HasAutoTrigger)) return true;
        return false;
    }

    public static void ApplyAutoState(DoorPassState st, in DoorFact df)
    {
        if (st == null) return;
        st.AutoPowered = df.IsPowered;
        st.AutoActivating = df.IsActivating;
        if (df.CircuitInspected || df.HasAutoTrigger)
        {
            st.HasAutoTrigger = df.HasAutoTrigger;
            st.TriggerX = df.TriggerTile.x;
            st.TriggerY = df.TriggerTile.y;
            st.TriggerRadius = df.TriggerRadius;
        }
    }

    public static DoorFact ReadFact(EntityManager em, Entity e, int2 tile, ObjectDataCD od)
    {
        var kind = AIEdge.Doors.TryGetValue(tile, out var d) ? d.kind : DoorKind.Manual;
        bool open = AIDoorPass.IsOpen(kind, od.variation, AIDoorPass.IsOpen(od.variation));
        return new DoorFact
        {
            Entity = e.Index != 0 ? e : EntityFor(tile),
            Id = od.objectID,
            Tile = tile,
            Variation = od.variation,
            Kind = kind,
            IsOpen = open,
            CircuitNote = "",
        };
    }

    public static void InspectCircuit(World server, ref DoorFact fact, int2? reachFrom = null, float3? viewerPos = null, Entity player = default)
    {
        fact.CircuitInspected = true;
    }

    public static DoorFact? FirstAt(World server, int2 tile) => FirstAt(server, tile, false, null, null, default);

    public static DoorFact? FirstAt(World server, int2 tile, bool withCircuit, int2? reachFrom = null, float3? viewerPos = null, Entity player = default)
    {
        if (!AIEdge.Doors.TryGetValue(tile, out var d)) return null;
        var fact = ReadFact(server.EntityManager, EntityFor(tile), tile, new ObjectDataCD { objectID = d.id, variation = d.variation });
        if (withCircuit) InspectCircuit(server, ref fact, reachFrom, viewerPos, player);
        return fact;
    }

    public static Dictionary<int2, (Entity e, ObjectID id, int variation)> InWindowLastByTile(World server, int2 center, int radius)
    {
        var r = new Dictionary<int2, (Entity, ObjectID, int)>();
        foreach (var kv in AIEdge.Doors)
            if (Math.Abs(kv.Key.x - center.x) <= radius && Math.Abs(kv.Key.y - center.y) <= radius)
                r[kv.Key] = (EntityFor(kv.Key), kv.Value.id, kv.Value.variation);
        return r;
    }

    public static Dictionary<int2, DoorFact> InWindowFactsLastByTile(World server, int2 center, int radius, float3? viewerPos = null)
    {
        var r = new Dictionary<int2, DoorFact>();
        foreach (var kv in AIEdge.Doors)
            if (Math.Abs(kv.Key.x - center.x) <= radius && Math.Abs(kv.Key.y - center.y) <= radius)
                if (!viewerPos.HasValue || AIVision.CanSee(viewerPos.Value, (float2)kv.Key))
                    r[kv.Key] = ReadFact(server.EntityManager, EntityFor(kv.Key), kv.Key, new ObjectDataCD { objectID = kv.Value.id, variation = kv.Value.variation });
        return r;
    }
}

public static class AIWallData
{
    public static bool TryGet(World server, int tileset, out int hp, out int red, out ObjectID obj) { hp = 0; red = 0; obj = ObjectID.None; return false; }
}

public static class AITunnel
{
    public static int PlannedDamage(World server, Entity player, out int eff, out string note) { eff = 0; note = ""; return 20; }
    public static int PlannedDamage(World server, Entity player, out int eff, out string note, out string tool, bool wall = true) { eff = 0; note = ""; tool = "맨손"; return 20; }
}

public static class AIEdge
{
    public static readonly HashSet<int2> WalkDoors = new HashSet<int2>();
    public static readonly Dictionary<int2, Door> Doors = new Dictionary<int2, Door>();
    public static readonly List<string> Events = new List<string>();
    public static readonly List<int2> OwedHostDoors = new List<int2>();
    public static bool IsWalkDoorTile(int2 p) => WalkDoors.Contains(p);
    public static int2 StandTile(World w, float3 p) => AIBody.TileOf(p);
    public static bool PassDoorTile(int2 p) => IsWalkDoorTile(p) || (ExtraWalkDoor != null && ExtraWalkDoor(p));
    public static Func<int2, bool> ExtraWalkDoor;
    public static Func<IEnumerable<int2>> ExtraWalkDoorTiles;
    public static int PlanMutationVer => 0;
    public static HashSet<int2> ShutDoorsNear(World w, int2 p, int r)
    {
        var s = new HashSet<int2>();
        foreach (var kv in Doors)
            if (!AIDoorPass.IsOpen(kv.Value.variation) && Math.Abs(kv.Key.x - p.x) <= r && Math.Abs(kv.Key.y - p.y) <= r)
                s.Add(kv.Key);
        return s;
    }
    public static bool PlanActive => false;
    public static bool AnyPlanActive => PlanActive;
    public static bool IsInside(int2 p) => false;
    public static bool SharedCrossDoorToward(int2 at, int2 target, Func<int2, bool> used, float maxDist, out int2 door) { door = default; return false; }
    public static List<(int x, int y)> SharedJoiningEdgeDoors(int2 at, int2 target, Func<int2, bool> used) => new List<(int x, int y)>();
    public static List<(int x, int y)> SharedJoiningEdgeDoors(int2 at, int2 target, Func<int2, bool> used, out HashSet<(int x, int y)> excluded) { excluded = new HashSet<(int x, int y)>(); return new List<(int x, int y)>(); }
    public static List<int2> OwnDoorTiles = new List<int2>(), MyDoorTiles = new List<int2>();
    public static List<int2> TeamDoorTiles() => new List<int2>();
    public static void OweHostDoor(World w, float3 pos, int2 doorTile, int2 from)
    {
        OwedHostDoors.Add(doorTile);
        Events.Add($"owe:{doorTile.x},{doorTile.y}");
    }
    public class Door { public ObjectID id; public DoorKind kind; public int variation; }
    public static Door DoorAt(World w, int2 t, float3 p) => Doors.TryGetValue(t, out var d) ? d : null;
    public static void Reset()
    {
        WalkDoors.Clear(); Doors.Clear(); Events.Clear(); OwedHostDoors.Clear();
        OwnDoorTiles.Clear(); MyDoorTiles.Clear(); ExtraWalkDoor = null; ExtraWalkDoorTiles = null;
    }
}

public static class AIBaseGuard
{
    public static (int x, int y) StandTile(float px, float py, Func<(int x, int y), bool> canStand)
        => ((int)Math.Round(px), (int)Math.Round(py));

    public static (int x, int y) PlanFrom(float x, float y, Func<(int x, int y), bool> terrain, Func<(int x, int y), bool> allowed, (int x, int y)? target = null, Func<(int x, int y), (int x, int y), bool> edgeAllowed = null)
        => ((int)Math.Round(x), (int)Math.Round(y));
}

public static class AIPlaceGrid
{
    public const int SpawnPadHalf = 2;
    public static bool SpawnPad(int x, int y) => false;
}

public static class AIMoveTrace
{
    public static bool On;
    public static string Nav;
    public static string T(int2 p) => p.ToString();
}
