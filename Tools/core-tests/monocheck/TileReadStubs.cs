// TileReadStubs.cs — the game and Entities types AITileReader touches, Unity-free, so the reader's own source (the part
// of AITileReader.cs before AIWallData, cut out by tileread.sh) compiles and runs on Unity's Mono against a synthetic
// sub map world. Same member shapes as the game's (Pug.ECS.Components SubMapLayer: TileCD layer + FixedArray512
// bitfield, 520 bytes; SubMapLayerExtensions.GetByRef(ref SubMapLayer, int2) reads row y, bit x; Pug.Other TileAccessor
// .DefaultTile; Unity.Entities EntityManager / DynamicBuffer / EntityQuery). Every EntityManager call is counted, and a
// DynamicBuffer read after its storage was reallocated or its entity destroyed throws (a stale buffer, which the
// real one would read as garbage).
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Pug.UnityExtensions
{
    public struct FixedArray512
    {
        // 64 rows of 64 bits = 512 bytes, inline like the game's (8 x FixedArray64)
        public ulong r00, r01, r02, r03, r04, r05, r06, r07, r08, r09, r10, r11, r12, r13, r14, r15,
            r16, r17, r18, r19, r20, r21, r22, r23, r24, r25, r26, r27, r28, r29, r30, r31,
            r32, r33, r34, r35, r36, r37, r38, r39, r40, r41, r42, r43, r44, r45, r46, r47,
            r48, r49, r50, r51, r52, r53, r54, r55, r56, r57, r58, r59, r60, r61, r62, r63;
        public static ref ulong Row(ref FixedArray512 a, int y)
        {
            switch (y)
            {
                case 0: return ref a.r00; case 1: return ref a.r01; case 2: return ref a.r02; case 3: return ref a.r03;
                case 4: return ref a.r04; case 5: return ref a.r05; case 6: return ref a.r06; case 7: return ref a.r07;
                case 8: return ref a.r08; case 9: return ref a.r09; case 10: return ref a.r10; case 11: return ref a.r11;
                case 12: return ref a.r12; case 13: return ref a.r13; case 14: return ref a.r14; case 15: return ref a.r15;
                case 16: return ref a.r16; case 17: return ref a.r17; case 18: return ref a.r18; case 19: return ref a.r19;
                case 20: return ref a.r20; case 21: return ref a.r21; case 22: return ref a.r22; case 23: return ref a.r23;
                case 24: return ref a.r24; case 25: return ref a.r25; case 26: return ref a.r26; case 27: return ref a.r27;
                case 28: return ref a.r28; case 29: return ref a.r29; case 30: return ref a.r30; case 31: return ref a.r31;
                case 32: return ref a.r32; case 33: return ref a.r33; case 34: return ref a.r34; case 35: return ref a.r35;
                case 36: return ref a.r36; case 37: return ref a.r37; case 38: return ref a.r38; case 39: return ref a.r39;
                case 40: return ref a.r40; case 41: return ref a.r41; case 42: return ref a.r42; case 43: return ref a.r43;
                case 44: return ref a.r44; case 45: return ref a.r45; case 46: return ref a.r46; case 47: return ref a.r47;
                case 48: return ref a.r48; case 49: return ref a.r49; case 50: return ref a.r50; case 51: return ref a.r51;
                case 52: return ref a.r52; case 53: return ref a.r53; case 54: return ref a.r54; case 55: return ref a.r55;
                case 56: return ref a.r56; case 57: return ref a.r57; case 58: return ref a.r58; case 59: return ref a.r59;
                case 60: return ref a.r60; case 61: return ref a.r61; case 62: return ref a.r62; default: return ref a.r63;
            }
        }
    }
}
namespace PugTilemap
{
    public static class TileTypeUtility
    {
        // A fixed table (the game's is a static array too). Some kinds sit below default(TileCD)'s none, so a cell whose
        // layers are all of those keeps Top = default — the edge the reader must keep.
        // 칸 읽기 빠른 길 2: fence, immune, dugUpGround, wateredGround added (the kinds DoorWall, IsImmune, IsDug, IsWatered look for);
        // immune sits below none too, dugUpGround ties roofHole; water (was -1, never on top) now ties ground, so IsWater / IsLava
        // answer both ways (the first of equal priority stays Top)
        static readonly int[] Priority = { 0, 5, 9, 3, 7, 5, 6, 8, 2, -2, 4, 1, 10, -3, 4, 11, 9, 9, 9 };
        public static int GetSurfacePriority(this TileType t) => Priority[(int)t];
        public static bool IsWalkableTile(this TileType t) => t == TileType.ground || t == TileType.floor || t == TileType.bridge || t == TileType.rug || t == TileType.dugUpGround || t == TileType.wateredGround;
    }
}
namespace Unity.Physics { internal static class TileReadStubNs { } }
namespace Unity.Transforms { internal static class TileReadStubNs { } }
namespace UnityEngine { internal static class TileReadStubNs { } }
namespace Unity.Collections
{
    // An alias of a buffer's elements (DynamicBuffer.AsNativeArray): reading it after the buffer's storage moved throws, like the buffer
    public struct NativeArray<T> where T : struct
    {
        internal T[] Items; internal Action Check;
        // Length is the length taken with the alias (the game's m_Length field; reading it touches no buffer memory, so no check)
        public int Length => Items?.Length ?? 0;
        // the game's NativeArray.Equals: the same pointer (here: the same storage array) and the same length
        public bool Equals(NativeArray<T> o) => ReferenceEquals(Items, o.Items) && Length == o.Length;
        public ReadOnlySpan<T> AsReadOnlySpan() { Check(); return new ReadOnlySpan<T>(Items); }
    }
    public struct NativeParallelHashMap<TKey, TValue>
    {
        internal Dictionary<TKey, TValue> D;
        public bool IsCreated => D != null;
        public bool TryGetValue(TKey key, out TValue value) { Unity.Entities.StubCounts.MapGets++; return D.TryGetValue(key, out value); }
    }
}
namespace Unity.Entities
{
    public static class StubCounts
    {
        public static long MapGets, Exists, HasBuffer, GetBuffer, Queries, QueryDisposes, Singletons, Counts, Versions;
        public static void Reset() { MapGets = Exists = HasBuffer = GetBuffer = Queries = QueryDisposes = Singletons = Counts = Versions = 0; }
    }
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
    public struct ComponentType
    {
        public Type T;
        public static ComponentType ReadOnly<T>() => new ComponentType { T = typeof(T) };
    }
    public interface IBufferElementData { }
    // The storage of one entity's buffer. Realloc() swaps the array (a resize past capacity); a DynamicBuffer taken before
    // then is stale.
    public sealed class BufferStore<T> where T : struct
    {
        public T[] Items = new T[0];
        public int Gen;
        public bool Dead;
        public void Realloc() { Items = (T[])Items.Clone(); Gen++; }
    }
    public struct DynamicBuffer<T> where T : struct
    {
        internal BufferStore<T> S;
        internal int Gen;
        internal T[] Items;
        void Check() { if (S.Dead || S.Gen != Gen) throw new InvalidOperationException("stale DynamicBuffer read (taken before a reallocation / destroy)"); }
        public int Length { get { Check(); return Items.Length; } }
        public T this[int i] { get { Check(); return Items[i]; } }
        public Unity.Collections.NativeArray<T> AsNativeArray() { Check(); var me = this; return new Unity.Collections.NativeArray<T> { Items = Items, Check = () => me.Check() }; }
    }
    public sealed class StubWorldData
    {
        public uint GlobalSystemVersion = 1;
        public int EntityOrderVersion = 1;
        public readonly Dictionary<Entity, object> Buffers = new Dictionary<Entity, object>();   // entity -> BufferStore<T> (or null: no buffer)
        public readonly HashSet<Entity> Alive = new HashSet<Entity>();
        public readonly Dictionary<Type, object> Singletons = new Dictionary<Type, object>();
        public readonly HashSet<int> LiveQueries = new HashSet<int>();
        public int NextQuery = 1;
    }
    public sealed class World
    {
        public readonly StubWorldData D = new StubWorldData();
        public bool IsCreated = true;
        public EntityManager EntityManager => new EntityManager { D = D };
    }
    public struct EntityQuery : IDisposable
    {
        internal StubWorldData D; internal Type T; internal int Id;
        public int CalculateEntityCount() { StubCounts.Counts++; return D.Singletons.ContainsKey(T) ? 1 : 0; }
        public TC GetSingleton<TC>() { StubCounts.Singletons++; return (TC)D.Singletons[typeof(TC)]; }
        public void Dispose() { StubCounts.QueryDisposes++; D.LiveQueries.Remove(Id); }
    }
    public struct EntityManager
    {
        internal StubWorldData D;
        public uint GlobalSystemVersion { get { StubCounts.Versions++; return D.GlobalSystemVersion; } }
        public int EntityOrderVersion { get { StubCounts.Versions++; return D.EntityOrderVersion; } }
        public EntityQuery CreateEntityQuery(params ComponentType[] types)
        {
            StubCounts.Queries++;
            int id = D.NextQuery++; D.LiveQueries.Add(id);
            return new EntityQuery { D = D, T = types[0].T, Id = id };
        }
        public bool IsQueryValid(EntityQuery q) => q.D == D && D.LiveQueries.Contains(q.Id);
        public bool Exists(Entity e) { StubCounts.Exists++; return D.Alive.Contains(e); }
        public bool HasBuffer<T>(Entity e) where T : struct { StubCounts.HasBuffer++; return D.Buffers.TryGetValue(e, out var b) && b is BufferStore<T>; }
        public DynamicBuffer<T> GetBuffer<T>(Entity e, bool isReadOnly = false) where T : struct
        {
            StubCounts.GetBuffer++;
            var s = (BufferStore<T>)D.Buffers[e];
            return new DynamicBuffer<T> { S = s, Gen = s.Gen, Items = s.Items };
        }
    }
}

public enum TileType { none, ground, wall, ore, bigRoot, water, floor, bridge, pit, rug, roofHole, debris, fence, immune, dugUpGround, wateredGround, thinWall, greatWall, ancientCrystal }
[Serializable]
public struct TileCD : IEquatable<TileCD>
{
    public int tileset;
    public TileType tileType;
    public bool Equals(TileCD o) => tileset == o.tileset && tileType == o.tileType;
    public override string ToString() => tileType + "/" + tileset;
}
public struct SubMapLayer
{
    public TileCD layer;
    public Pug.UnityExtensions.FixedArray512 bitfield;
}
public struct SubMapLayerBuffer : Unity.Entities.IBufferElementData
{
    public SubMapLayer data;
}
public static class SubMapLayerExtensions
{
    public static bool GetByRef(ref this SubMapLayer l, int2 p) => GetByRef(ref l, p.x, p.y);
    public static bool GetByRef(ref this SubMapLayer l, int x, int y) => ((Pug.UnityExtensions.FixedArray512.Row(ref l.bitfield, y) >> (x & 63)) & 1UL) != 0UL;
    public static void Set(ref this SubMapLayer l, int x, int y) => Pug.UnityExtensions.FixedArray512.Row(ref l.bitfield, y) |= 1UL << (x & 63);
    public static void Unset(ref this SubMapLayer l, int x, int y) => Pug.UnityExtensions.FixedArray512.Row(ref l.bitfield, y) &= ~(1UL << (x & 63));
}
public struct SubMapRegistry
{
    public Unity.Collections.NativeParallelHashMap<int2, Unity.Entities.Entity> IndexToEntity;
}
public struct TileAccessor
{
    public static readonly TileCD DefaultTile = new TileCD { tileType = TileType.wall, tileset = 2 };
}
// waitdiag (2026-11-14): the frame profiler sections the reader opens (tile.registry, tile.getbuf); counted here, not timed
public static class AIFrameProf
{
    private static readonly Dictionary<string, int> _ids = new Dictionary<string, int>();
    public static readonly int[] N = new int[16];
    public static int Id(string name) { if (!_ids.TryGetValue(name, out int i)) _ids[name] = i = _ids.Count; return i; }
    public static int Count(string name) => _ids.TryGetValue(name, out int i) ? N[i] : 0;
    public struct Scope : IDisposable { private readonly int _i; public Scope(int i) { _i = i; } public void Dispose() { N[_i]++; } }
}
// 칸 읽기 빠른 길 3 (2026-11-15): the test switch the reader's TEST ONLY watch looks at (testcmds.on) and the mod's log, kept
public static class AITestSwitches { public static bool Test; }
public static class AIPlayerSpikeMod
{
    public static readonly List<string> Lines = new List<string>();
    public static void Log(string msg) => Lines.Add(msg);
}
