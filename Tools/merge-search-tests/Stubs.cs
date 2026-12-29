// Stubs.cs — the game, Entities and mod types the AITunnel class (AITunnel.cs up to the tunnel skill, cut by run.sh)
// touches, over a synthetic map (Sim). Every fact the planner reads comes from Sim.Map; the reads, edge asks and plan
// log lines are recorded so the harness can compare them. Not the game's behaviour: just a deterministic world.
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Unity.Entities;

namespace PugTilemap { internal static class MergeStubNs { } }
namespace Unity.Collections { internal static class MergeStubNs { } }
namespace Unity.Transforms { internal static class MergeStubNs { } }
namespace UnityEngine { internal static class MergeStubNs { } }
namespace Unity.Entities
{
    public struct Entity : IEquatable<Entity>
    {
        public int Index, Version;
        public static readonly Entity Null = default;
        public bool Equals(Entity o) => Index == o.Index && Version == o.Version;
        public override bool Equals(object o) => o is Entity e && Equals(e);
        public override int GetHashCode() => Index * 31 + Version;
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }
    public struct DynamicBuffer<T> where T : struct
    {
        public int Length => 0;
        public T this[int i] => default;
    }
    public struct EntityManager
    {
        public bool Exists(Entity e) => false;
        public bool HasComponent<T>(Entity e) => false;
        public T GetComponentData<T>(Entity e) where T : struct => default;
        public bool HasBuffer<T>(Entity e) where T : struct => false;
        public DynamicBuffer<T> GetBuffer<T>(Entity e, bool ro = false) where T : struct => default;
    }
    public sealed class World { public EntityManager EntityManager => default; }
}

public enum ObjectID { None = 0, DirtWall = 1, StoneWall = 2, TinWall = 3, IronWall = 4, ScarletWall = 5, BombWall = 6, BigRoot = 7, Pot = 8, Crate = 9, Unknown10 = 10 }
public enum ConditionID { None, MiningIncrease }
public struct Condition { public ConditionID id; public int value; }
public struct GivesConditionsWhenEquippedBuffer { public Condition equipmentCondition; }
public struct ObjectDataCD { public ObjectID objectID; public int variation, amount; }
public struct ContainedObjectsBuffer { public ObjectDataCD objectData; public ObjectID objectID => objectData.objectID; public int variation => objectData.variation; }
public struct EquippedObjectCD { public ContainedObjectsBuffer containedObject; }
public enum TileType { none, ground, wall, bigRoot, water, pit }   // crossfill X2: pit
public struct TileCD { public int tileset; public TileType tileType; }
public sealed class StepResult { }

// ---- the synthetic world
// crossfill X2 (설계 6절 M7): Water's top is water (tileset 0), Lava water of tileset 3, Pit a pit — the old code reads no top of
// a tile it cannot walk, so the old plans are the same
public enum K : byte { Open, Wall, Root, Door, Obj, Brk, Water, Pit, Lava, WaterGround, ImmuneWall, ImmuneFloor }   // crossfill2 C3: WaterGround = water over ground (walkable top)
public struct SimCell
{
    public K Kind;
    public int Tileset;          // Wall / Root data index
    public bool Mem;             // AIMemory.SeenTile
    public byte Map;             // AITravel.MapState out of view
    public byte Why;             // AITravel.MapWhy (AIMapWhy code; 0 Unknown)
    public bool HasMemTileset;   // When true, MemTileset overrides Tileset for remembered Wall/Root tiles
    public byte MemTileset;      // Remembered Wall/Root tileset (255 = unknown)
    public bool MemTilesetUnknown;
    public bool OverGround;      // Remembered water over ground (AITravel.OverGround)
    public bool Edge;            // AIEdge.OpensEdge
    public bool DoorThere;       // a door seen on a Door tile
    public bool DoorBlocked;     // an object (the door) blocks a Door tile in view
}
public static class Sim
{
    public static Dictionary<int2, SimCell> Map = new Dictionary<int2, SimCell>();
    public static float3 Pos;
    public static float ViewRadius = 6f;
    public static float2 HalfExtents = new float2(15f, 8.5f);
    public static bool EdgeActive;
    public static int EdgeVersion;
    public static Action<int2> BeforeRead;
    public static int Effect;    // the mining bonus (planned damage 20 + Effect)
    public static Dictionary<int, (bool ok, int hp, int red, ObjectID obj)> Walls = new Dictionary<int, (bool, int, int, ObjectID)>();
    public static Dictionary<int, (bool ok, int hp, int red, ObjectID obj)> Roots = new Dictionary<int, (bool, int, int, ObjectID)>();
    public static Dictionary<int2, (int hp, int red, ObjectID id, int span, int ent)> Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>();
    public static HashSet<ObjectID> Explosive = new HashSet<ObjectID>();
    public static HashSet<int2> HostDoors = new HashSet<int2>();
    public static ObservedGrid Grid;
    public static void SyncGrid()
    {
        var g = new ObservedGrid();
        foreach (var kv in Map)
            if (kv.Value.Map != AITravel.MapUnknown)
                g.Set(new AITravelRules.Cell(kv.Key.x, kv.Key.y), kv.Value.Map == AITravel.MapWalk && !kv.Value.OverGround);
        Grid = g;
    }
    public static int2? ThrowAt;  // the first read of this tile throws (an ECS read failing mid-search)
    public static bool ThrowAlways;   // 모드성능 검수1 L1: every read of ThrowAt throws (a read that keeps failing), not only the first
    public static readonly List<int2> Reads = new List<int2>();
    public static int TileReads;
    public static Action<int2> OnTileRead;
    public static readonly HashSet<int2> EdgeAsks = new HashSet<int2>();
    public static readonly List<string> PlaceLog = new List<string>();
    public static Func<int2, SimCell?> Gen;
    public static bool IsInView(float3 pos, int2 t)
    {
        float dx = t.x - pos.x, dz = t.y - pos.z;
        return dx * dx + dz * dz <= ViewRadius * ViewRadius;
    }
    public static SimCell Observe(SimCell c)
    {
        if (c.Map == AITravel.MapUnknown) return c;
        switch (c.Kind)
        {
            case K.Wall: c.Map = AITravel.MapBlocked; c.Why = 3; c.HasMemTileset = true; c.MemTileset = (byte)c.Tileset; c.MemTilesetUnknown = false; c.OverGround = false; break;
            case K.ImmuneWall: c.Map = AITravel.MapBlocked; c.Why = AIMapWhy.ImmuneWall; c.HasMemTileset = true; c.MemTileset = (byte)c.Tileset; c.MemTilesetUnknown = false; c.OverGround = false; break;
            case K.ImmuneFloor: c.Map = AITravel.MapWalk; c.Why = 9; c.HasMemTileset = false; c.MemTilesetUnknown = false; c.OverGround = false; break;
            case K.Root: c.Map = AITravel.MapBlocked; c.Why = 4; c.HasMemTileset = true; c.MemTileset = (byte)c.Tileset; c.MemTilesetUnknown = false; c.OverGround = false; break;
            case K.Lava: c.Map = AITravel.MapBlocked; c.Why = 5; c.HasMemTileset = false; c.MemTilesetUnknown = false; c.OverGround = false; break;
            case K.Water: c.Map = AITravel.MapBlocked; c.Why = 6; c.HasMemTileset = false; c.MemTilesetUnknown = false; c.OverGround = false; break;
            case K.Pit: c.Map = AITravel.MapBlocked; c.Why = 7; c.HasMemTileset = false; c.MemTilesetUnknown = false; c.OverGround = false; break;
            case K.Obj:
            case K.Brk: c.Map = AITravel.MapBlocked; c.Why = 1; c.HasMemTileset = false; c.MemTilesetUnknown = false; c.OverGround = false; break;
            case K.WaterGround: c.Map = AITravel.MapWalk; c.Why = 9; c.HasMemTileset = false; c.MemTilesetUnknown = false; c.OverGround = true; break;
            default: c.Map = AITravel.MapWalk; c.Why = 9; c.HasMemTileset = false; c.MemTilesetUnknown = false; c.OverGround = false; break;
        }
        return c;
    }
    public static bool Cell(int2 t, out SimCell c)
    {
        if (Map.TryGetValue(t, out c)) return true;
        if (Gen != null) { var g = Gen(t); if (g.HasValue) { c = g.Value; return true; } }
        return false;
    }
}

public static class AIVision
{
    public static float2 HalfExtents() => Sim.HalfExtents;
    public static bool CanSee(float3 pos, int2 t)
    {
        Sim.Reads.Add(t);   // ReadFact asks this first: one entry per fact read (search and validation)
        Sim.BeforeRead?.Invoke(t);
        if (Sim.ThrowAt.HasValue && math.all(Sim.ThrowAt.Value == t)) { if (!Sim.ThrowAlways) Sim.ThrowAt = null; throw new InvalidOperationException("stub read failure"); }
        if (!Sim.Cell(t, out _)) return false;
        float dx = t.x - pos.x, dz = t.y - pos.z;
        return dx * dx + dz * dz <= Sim.ViewRadius * Sim.ViewRadius;
    }
}
public static class AITravel
{
    internal const byte MapUnknown = 0, MapWalk = 1, MapBlocked = 2;
    internal static int MapRev;
    internal static bool TestOnlyNothingNew;
    internal static AITravelRules.Cell Cell(int2 p) => new AITravelRules.Cell(p.x, p.y);
    internal readonly struct ObservedTile
    {
        public readonly byte State;
        public readonly byte Why;
        public readonly byte Tileset;
        public readonly bool WaterOverGround;
        public ObservedTile(byte state, byte why, byte tileset, bool waterOverGround)
        { State = state; Why = why; Tileset = tileset; WaterOverGround = waterOverGround; }
    }
    internal static byte MapState(int2 p) => Sim.Cell(p, out var c) ? (c.Map == MapUnknown ? MapUnknown : c.OverGround ? MapBlocked : c.Map) : MapUnknown;
    internal static bool Known(int2 p) => Sim.Cell(p, out var c) && c.Map != MapUnknown;
    internal static bool KnownDamageFloor(int2 p) => false;
    private static ObservedGrid GridNow()
    {
        if (Sim.Grid != null) return Sim.Grid;
        var g = new ObservedGrid();
        foreach (var kv in Sim.Map)
            if (kv.Value.Map != MapUnknown)
                g.Set(new AITravelRules.Cell(kv.Key.x, kv.Key.y), kv.Value.Map == MapWalk && !kv.Value.OverGround);
        return g;
    }
    internal static int ConnectedUnknown(int2 t) => TestOnlyNothingNew ? 0 : GridNow().CountConnectedUnknown(t.x, t.y);
    internal static bool HasForwardUnknown(int2 t, int2 dir)
    {
        if (TestOnlyNothingNew) return false;
        var rect = AIViewRect.NoveltyRect(new float2(t.x, t.y), AIVision.HalfExtents());
        return GridNow().HasForwardUnknown(t.x, t.y, dir.x, dir.y, rect.X0, rect.Y0, rect.X1, rect.Y1);
    }
    internal static int DeepForwardNovelty(int2 t, int2 dir)
    {
        if (TestOnlyNothingNew) return 0;
        var rect = AIViewRect.NoveltyRect(new float2(t.x, t.y), AIVision.HalfExtents());
        return GridNow().ForwardAndTotalNovelty(t.x, t.y, dir.x, dir.y, rect.X0, rect.Y0, rect.X1, rect.Y1);
    }
    internal static int Novelty(int2 t)
    {
        if (TestOnlyNothingNew) return 0;
        var rect = AIViewRect.NoveltyRect(new float2(t.x, t.y), AIVision.HalfExtents());
        return GridNow().CountUnknown(rect.X0, rect.Y0, rect.X1, rect.Y1);
    }
    internal static byte MapWhy(int2 p) => Sim.Cell(p, out var c) && c.Map == MapBlocked && !c.OverGround ? c.Why : (byte)0;
    internal static bool TryGetObservedTile(int2 p, out ObservedTile tile)
    {
        if (!Sim.Cell(p, out var c) || c.Map == MapUnknown) { tile = default; return false; }
        bool og = c.OverGround;
        byte state = og ? MapBlocked : c.Map;
        byte why = og || c.Map == MapWalk ? (byte)9 : c.Why;
        byte ts = !og && c.Map == MapBlocked && AIMapWhy.HasTileset(why) && c.HasMemTileset && !c.MemTilesetUnknown
            ? c.MemTileset
            : (byte)255;
        tile = new ObservedTile(state, why, ts, og);
        return true;
    }
}
public static class AIMoveTacticClient
{
    internal static bool IsBreachFloorActiveForCurrent() => false;
    internal static bool IsBreachFloorActiveForCurrent(float now) => false;
}
public static class AIMemory
{
    public static bool SeenTile(int2 t) => Sim.Cell(t, out var c) && c.Mem;
    public static void Load() { }
    public static void MarkDirty() { }
    public static int Novelty(int2 t) => 0;
}
public sealed class AITileReader
{
    public AITileReader(World server) { }
    public struct Cell
    {
        public bool HasWall, HasOre, HasRoot, HasImmune, Walkable;
        public bool HasWater, HasBridge, HasDamageFloor;   // crossfill2 C3
        public TileCD Wall, Top, Root;
    }
    public void Read(int2 p, out Cell c)
    {
        Sim.TileReads++;
        Sim.OnTileRead?.Invoke(p);
        c = default;
        if (!Sim.Cell(p, out var s)) { c.HasWall = true; c.Wall = new TileCD { tileset = 0, tileType = TileType.wall }; return; }
        switch (s.Kind)
        {
            case K.Wall: c.HasWall = true; c.Wall = new TileCD { tileset = s.Tileset, tileType = TileType.wall }; break;
            case K.ImmuneWall: c.HasWall = true; c.HasImmune = true; c.Wall = new TileCD { tileset = s.Tileset, tileType = TileType.wall }; break;
            case K.ImmuneFloor: c.HasImmune = true; c.Walkable = true; c.Top = new TileCD { tileType = TileType.ground }; break;
            case K.Root: c.HasRoot = true; c.Root = new TileCD { tileset = s.Tileset, tileType = TileType.bigRoot }; break;
            case K.Water: c.Top = new TileCD { tileset = 0, tileType = TileType.water }; break;
            case K.Lava: c.Top = new TileCD { tileset = 3, tileType = TileType.water }; break;
            case K.Pit: c.Top = new TileCD { tileset = 0, tileType = TileType.pit }; break;
            case K.WaterGround: c.Walkable = true; c.HasWater = true; c.Top = new TileCD { tileType = TileType.ground }; break;
            default: c.Walkable = true; c.Top = new TileCD { tileType = TileType.ground }; break;
        }
    }
}
public static class AIWallData
{
    public static string RiskText(World server, ObjectID obj) => IsExplosive(server, obj) ? " (폭발 벽)" : "";
    public static bool IsExplosive(World server, ObjectID obj) => Sim.Explosive.Contains(obj);
    public static bool TryGet(World server, int tileset, out int health, out int reduction, out ObjectID obj)
    {
        if (Sim.Walls.TryGetValue(tileset, out var w)) { health = w.hp; reduction = w.red; obj = w.obj; return w.ok; }
        health = 0; reduction = 0; obj = ObjectID.None; return false;
    }
    public static bool TryGetTile(World server, TileType tileType, int tileset, out int health, out int reduction, out ObjectID obj)
    {
        if (Sim.Roots.TryGetValue(tileset, out var w)) { health = w.hp; reduction = w.red; obj = w.obj; return w.ok; }
        health = 0; reduction = 0; obj = ObjectID.None; return false;
    }
    public static int EstimateMiningDamage(World server, Entity player, out int miningEffect) { miningEffect = Sim.Effect; return 20 + Sim.Effect; }
}
public sealed class DoorView { }
public static class AIEdge
{
    public static bool PlanActive => Sim.EdgeActive;
    public static bool AnyPlanActive => Sim.EdgeActive;
    public static int PlanMutationVer => Sim.EdgeVersion;
    public static int2 StandTile(World server, float3 pos) => new int2((int)math.round(pos.x), (int)math.round(pos.z));
    public static bool OpensEdge(int2 t) { Sim.EdgeAsks.Add(t); return Sim.Cell(t, out var c) && c.Edge; }
    public static bool IsProtectedRoot(int2 t) { Sim.EdgeAsks.Add(t); return Sim.Cell(t, out var c) && c.Edge; }
    public static bool IsWalkDoorTile(int2 t) => Sim.Cell(t, out var c) && c.Kind == K.Door;
    public static bool PassDoorTile(int2 t) => IsWalkDoorTile(t) || Sim.HostDoors.Contains(t);
    public static DoorView DoorAt(World server, int2 tile, float3 me) => Sim.Cell(tile, out var c) && c.DoorThere ? new DoorView() : null;
}
public static class AIObjects
{
    public struct Breakable { public Entity e; public ObjectID id; public int hp, red, span; }
    public static HashSet<int2> BlockedInViewAt(World server, Entity player, float3 pos, Dictionary<int2, Breakable> breakables)
    {
        var set = new HashSet<int2>();
        foreach (var kv in Sim.Map)
        {
            float dx = kv.Key.x - pos.x, dz = kv.Key.y - pos.z;
            if (dx * dx + dz * dz > Sim.ViewRadius * Sim.ViewRadius) continue;
            var c = kv.Value;
            if (c.Kind == K.Obj || c.Kind == K.Brk || (c.Kind == K.Door && c.DoorBlocked)) set.Add(kv.Key);
            if (c.Kind == K.Brk && Sim.Breakables.TryGetValue(kv.Key, out var b))
                breakables[kv.Key] = new Breakable { e = new Entity { Index = b.ent, Version = 1 }, id = b.id, hp = b.hp, red = b.red, span = b.span };
        }
        return set;
    }
    internal static HashSet<int2> FrameBlocked;
    internal static HashSet<int2> FrameOccupied;
    internal static Dictionary<int2, Breakable> FrameBreakables;
    private static readonly HashSet<int2> EmptyOccupied = new HashSet<int2>();
    public static HashSet<int2> BlockedInView(World server, Entity player, out int n) { n = 0; return FrameBlocked ?? BlockedInViewAt(server, player, Sim.Pos, new Dictionary<int2, Breakable>()); }
    public static HashSet<int2> OccupiedInView(World server, Entity player) => FrameOccupied ?? EmptyOccupied;
    public static HashSet<int2> OccupiedInViewAt(World server, Entity player, float3 pos, HashSet<int2> blocked = null) => FrameOccupied ?? blocked ?? EmptyOccupied;
    public static Dictionary<int2, Breakable> BreakableInView(World server, Entity player) { if (FrameBreakables != null) return FrameBreakables; var d = new Dictionary<int2, Breakable>(); BlockedInViewAt(server, player, Sim.Pos, d); return d; }
}
public static class AIBody
{
    public static float3 Pos(World server, Entity player) => Sim.Pos;
    public static bool CanHold(World server, Entity player, bool mining, out string tool, out string why, bool wall = true) { tool = "곡괭이"; why = ""; return true; }
    // the tool HandSlot would take (ToolShortCheck sets one; null: an unnamed tool priced as bare hands with the lasting bonus Sim.Effect)
    public static (string Tool, ObjectID Id, int Variation, bool Held, bool Broken, int Lasting)? PlanTool;
    public static bool PlannedMiningTool(World server, Entity player, bool wall, out string tool, out ObjectID id, out int variation, out bool held, out bool broken, out int lasting)
    {
        if (PlanTool is { } t) { tool = t.Tool; id = t.Id; variation = t.Variation; held = t.Held; broken = t.Broken; lasting = t.Lasting; return true; }
        tool = "곡괭이"; id = ObjectID.None; variation = 0; held = false; broken = false; lasting = Sim.Effect; return true;
    }
    public static bool CanHitObject(World server, Entity player, out string what, out string why) { what = "곡괭이"; why = ""; return true; }
    public static ObjectID FindWeapon(World server, Entity player, out bool broken) { broken = false; return ObjectID.None; }
    public static bool IsBeamWeapon(ObjectID w) => false;
    public static int WeaponSlotForAttack(World server, Entity player) => -1;
}
public static class AIVitals { public static bool WeaponData(World server, ObjectID w, out int damage, out float cooldown) { damage = 0; cooldown = 0; return false; } }
public static class AIMiningData { public const int Bare = 20; }
public static class AIInventory { public static Entity Prefab(World server, ContainedObjectsBuffer b) => Entity.Null; }
public static class AIGameData { public static Entity LevelEntity(EntityManager em, Entity prefab, int variation, out int level) { level = 0; return Entity.Null; } }
public static class AIPlaceGoal { public static void LogChangedBy(string key, string result, string line) { Sim.PlaceLog.Add(key + " => " + result); } }
public static class AITestSwitches { public static bool WorldProbe => false; }
public sealed class AILiveWorld { public static AILiveWorld Active; public void ProbeTile(int x, int y, int ts, int hp, int red, int bits) { } }
public static class AIPlayerSpikeMod { public static void Log(string s) { } public static void LogError(string s, Exception e = null) { } }
public static class AIFrameProf
{
    public struct Scope : IDisposable { public void Dispose() { } }
    public static Scope S(string name) => default;
    internal static Action<string, int> OnPlanSync;
    public static void PlanSyncAdd(string file, int line, double ms) { OnPlanSync?.Invoke(file, line); }   // 모드성능 S0: the PLAN-SYNC tally (the real one: AIFrameProf.cs)
}
internal static class AISlot { public const int Tunnel = 0, Count = 1; }
public sealed class AIAgent
{
    public static readonly AIAgent Cur = new AIAgent();
    internal readonly object[] Slots = new object[AISlot.Count];
    internal T Get<T>(int slot) where T : class, new() => (T)(Slots[slot] ?? (Slots[slot] = new T()));
}
public static class WayMemoryParams { public const float DefaultBlindNearSeconds = 90f; }
public sealed class MoveRunParams
{
    public const int DefaultDigBlindMaxWalls = 16;
    public const int DefaultDigBlindMaxFills = 16;
    public const int DefaultDigBlindMaxWalkTiles = 80;
    public int DigBlindMaxWalls = DefaultDigBlindMaxWalls;
    public int DigBlindMaxFills = DefaultDigBlindMaxFills;
    public int DigBlindMaxWalkTiles = DefaultDigBlindMaxWalkTiles;
    public bool DigBlindUnlimitedWalls;
    public float DigPendingWaitSeconds = 2f;
    public MoveRunParams Clone() => (MoveRunParams)MemberwiseClone();
    public float DriftTiles = 16f;
    public static readonly MoveRunParams Default = new MoveRunParams();
}
