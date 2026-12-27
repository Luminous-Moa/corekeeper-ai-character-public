// Minimal game stand-ins for the real AICombatBossRead.TryReadNonTargetPassByDodge (srccut.g.cs): one many-segment boss, the walk map read as the
// sense reads it (again after a while or on another tile), one character.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace PassByReadScene
{
    public struct Entity : IEquatable<Entity>
    {
        public int Index, Version;
        public static readonly Entity Null = default;
        public bool Equals(Entity o) => Index == o.Index && Version == o.Version;
        public override bool Equals(object obj) => obj is Entity o && Equals(o);
        public override int GetHashCode() => unchecked((Index * 397) ^ Version);
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }
    public enum ObjectID { None = 0, BossLarva = 3003, Caveling = 3050 }
    public struct SnakeMovementStateCD { public float attackRadius; public float3 facingDirection, currentDirection; }
    public struct SnakeSegmentsBuffer { public Entity segment; }
    public struct LocalTransform { public float3 Position; }
    public sealed class BufferStub<T>
    {
        private readonly List<T> _items;
        public BufferStub(List<T> items) { _items = items; }
        public int Length => _items.Count;
        public T this[int i] => _items[i];
    }
    public sealed class EntityManager
    {
        public SnakeMovementStateCD Snake;
        public readonly List<SnakeSegmentsBuffer> Segments = new List<SnakeSegmentsBuffer>();
        public readonly Dictionary<Entity, float3> Places = new Dictionary<Entity, float3>();
        public bool Exists(Entity e) => e != Entity.Null;
        public bool HasComponent<T>(Entity e) => true;
        public bool HasBuffer<T>(Entity e) => Segments.Count > 0;
        public BufferStub<T> GetBuffer<T>(Entity e, bool ro = false) => (BufferStub<T>)(object)new BufferStub<SnakeSegmentsBuffer>(Segments);
        public T GetComponentData<T>(Entity e)
        {
            if (typeof(T) == typeof(SnakeMovementStateCD)) return (T)(object)Snake;
            if (typeof(T) == typeof(LocalTransform)) return (T)(object)new LocalTransform { Position = Places[e] };
            return default;
        }
    }
    public sealed class World { public readonly EntityManager EntityManager = new EntityManager(); }
    public static class Time { public static int frameCount = 1; }

    public static class AICombatSense
    {
        public sealed class Foe { public Entity E; public ObjectID Id; public string Name = ""; public float3 Pos; public int Hp = 100; public bool TargetsMe; }
        public sealed class Reads
        {
            public float3 Me;
            public int Hp = 100;
            public readonly List<Foe> Foes = new List<Foe>();
            public readonly CombatGround Ground = new CombatGround(7);
        }
        public static Func<int, int, byte> Cells;
        public static int GroundAsked;
        public static CombatGround Ground(World server, Entity player, Reads st, float now)
        {
            GroundAsked++;
            var g = st.Ground;
            if (g.ReadDue(st.Me.x, st.Me.z, now, CombatScriptParams.Default.GroundSeconds)) g.Build(st.Me.x, st.Me.z, now, Cells);
            return g;
        }
        public static long EntityKey(Entity e) => ((long)e.Index << 32) | (uint)e.Version;
    }

    public static partial class AICombatBossRead
    {
        private struct PassByTrack { public int LastFrame; public float2 PrevPos; public float2 CurPos; }
        private static readonly Dictionary<(int idx, int ver), PassByTrack> _passByTrack = new Dictionary<(int, int), PassByTrack>();
        private static readonly List<AICombatBoss.PassBySegment> _passBySegScratch = new List<AICombatBoss.PassBySegment>(16);
        private static readonly List<(Entity seg, float3 pos, bool isHead)> _snakeSegScratch = new List<(Entity, float3, bool)>(16);
        private static readonly Dictionary<string, PassByMemory> _passByMem = new Dictionary<string, PassByMemory>(StringComparer.Ordinal);
        private static string AgentKey() => "ai";
        private static void EnsureWorldState() { }
        private static bool IsBossAllowed(World server, Entity boss, ObjectID id, float3 pos) => false;
        public static void Reset() { _passByTrack.Clear(); _passByMem.Clear(); AICombatSense.GroundAsked = 0; AICombatSense.Cells = (x, y) => CombatGround.Open; }
    }
}
