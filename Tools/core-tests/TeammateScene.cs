// ECS boundary for the actual SeenPlayer/AITeammates source in the core-tests source cut.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using TeammateScene.Unity.Entities;
using TeammateScene.Unity.Transforms;

namespace TeammateScene.Unity.Entities
{
    public struct Entity : IEquatable<Entity>
    {
        public int Index;
        public static Entity Null => default;
        public bool Equals(Entity other) => Index == other.Index;
        public override bool Equals(object obj) => obj is Entity other && Equals(other);
        public override int GetHashCode() => Index;
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }

    public class ComponentType
    {
        public static Type ReadOnly<T>() => typeof(T);
    }

    public sealed class Query : List<Entity>, IDisposable
    {
        public Query(IEnumerable<Entity> rows) : base(rows) { }
        public Query ToEntityArray(Collections.Allocator _) => this;
        public void Dispose() { }
    }

    public class EntityManager
    {
        private readonly List<Entity> entities = new List<Entity>();
        private readonly Dictionary<(Entity, Type), object> data = new Dictionary<(Entity, Type), object>();
        public Entity New()
        {
            var entity = new Entity { Index = entities.Count + 1 };
            entities.Add(entity);
            return entity;
        }
        public bool Exists(Entity e) => entities.Contains(e);
        public void Put<T>(Entity e, T value) => data[(e, typeof(T))] = value;
        public bool HasComponent<T>(Entity e) => data.ContainsKey((e, typeof(T)));
        public T GetComponentData<T>(Entity e) => (T)data[(e, typeof(T))];
        public Query CreateEntityQuery(params Type[] types) => new Query(entities.Where(e => types.All(t => data.ContainsKey((e, t)))));
    }
    public class World { public readonly EntityManager EntityManager = new EntityManager(); }
}
namespace TeammateScene.Unity.Collections { public enum Allocator { Temp } }
namespace TeammateScene.Unity.Transforms { public struct LocalTransform { public float3 Position; } }
namespace TeammateScene.UnityEngine
{
    public static class Time { public static float realtimeSinceStartup; }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 up => new Vector3(0, 1, 0);
        public static Vector3 zero => default;
    }
    public struct Plane
    {
        public Plane(Vector3 normal, Vector3 origin) { }
        public bool Raycast(Ray ray, out float enter) { enter = 1; return true; }
    }
    public struct Ray
    {
        public Vector3 hit;
        public Vector3 GetPoint(float enter) => hit;
    }
    public sealed class SceneCamera
    {
        public float orthographicSize = 12, aspect = 1;
        public int pixelWidth = 100, pixelHeight = 100;
        public bool Broken;
        public Ray ViewportPointToRay(Vector3 uv)
        {
            if (Broken) throw new InvalidOperationException("scene camera");
            return new Ray { hit = new Vector3((2 * uv.x - 1) * orthographicSize, 0, (2 * uv.y - 1) * orthographicSize) };
        }
    }
}

namespace TeammateScene
{
    public struct HealthCD { public int health, maxHealth; }
    public struct PlayerGhost { public string onlineName; }
    public struct Appearance { public string name; }
    public struct PlayerCustomizationCD { public Appearance customization; }
    public class SeenEnemy { public float3 pos; public string id; }
    public static class Manager { public static CameraManager camera = new CameraManager(); }
    public class CameraManager { public UnityEngine.SceneCamera gameCamera = new UnityEngine.SceneCamera(); }
    public static partial class AIPlayerSpikeMod
    {
        internal sealed class State { public Entity _serverPlayer = Entity.Null; }
        public static Entity AI;
        public static readonly List<string> Errors = new List<string>();
        public static void LogError(string msg, Exception error) => Errors.Add(msg);
    }
    public static class AIMotion
    {
        public static bool Swing(World w, Entity e, out int a, out int b, out int c)
        { a = b = c = 0; return e == AIPlayerSpikeMod.AI; }
    }
    public static class AISlot { public const int Mod = 0, Teammates = 11; }
    public partial class AIAgent
    {
        public static AIAgent Cur;
        public static AIAgent[] All;
        internal readonly object[] Slots = new object[24];
        public object State => Slots[AISlot.Teammates];
    }

    internal static class SightTests
    {
        internal static void Run()
        {
            var world = new World();
            var em = world.EntityManager;
            Entity Add(string name, float x, int hp)
            {
                var e = em.New();
                em.Put(e, new PlayerGhost { onlineName = name });
                em.Put(e, new LocalTransform { Position = new float3(x, 0, 0) });
                em.Put(e, new HealthCD { health = hp, maxHealth = 10 });
                return e;
            }
            AIAgent.Cur = new AIAgent();
            var player = Add("self", 0, 10);
            var first = Add("first host", 2, 10);
            var ai = Add("AI", 9, 10);
            Add("fallen", 1, 0);
            var host = Add("last host", 11, 10);
            Add("unseen", 13, 10);
            AIPlayerSpikeMod.AI = ai;
            var missing = new AIAgent();
            var teammate = new AIAgent();
            AIPlayerSpikeMod.StateOf(teammate)._serverPlayer = ai;
            AIAgent.All = new[] { missing, teammate, AIAgent.Cur };
            var cam = Manager.camera.gameCamera;
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            float MeasuredAt() => (float)typeof(AIVision).GetField("_measuredAt", fields).GetValue(null);
            float2 Extents() => (float2)typeof(AIVision).GetField("_halfExtents", fields).GetValue(null);
            // Start cold on each run of this fixture.
            typeof(AIVision).GetField("_measuredAt", fields).SetValue(null, -999f);
            typeof(AIVision).GetField("_halfExtents", fields).SetValue(null, default(float2));
            AIVision.MeasureNote = "";
            AIPlayerSpikeMod.Errors.Clear();
            cam.orthographicSize = 9;
            UnityEngine.Time.realtimeSinceStartup = 1;
            var cold = AITeammates.NearbyNames(world, player, 50f);
            Program.Check(cold.SequenceEqual(new[] { "first host(호스트)", "AI(AI)" })
                && MeasuredAt() == -999f && Extents().x == 0 && AIVision.MeasureNote == ""
                && missing.Slots[AISlot.Mod] == null && AIAgent.Cur.State == null && AIPlayerSpikeMod.Errors.Count == 0,
                "memory nearby: first camera measurement and AI classification do not create any cache or missing slot");
            cam.orthographicSize = 12;
            var seen = AITeammates.Visible(world, player);
            Program.Check(seen.Select(p => p.name).SequenceEqual(new[] { "fallen", "first host", "AI", "last host" })
                && seen[0].doing == "쓰러져 있음" && seen[2].doing == "무기·도구를 휘두르는 중",
                "memory sight: visible order, life and swing match the original observation");
            Program.Check(MeasuredAt() == 1 && Extents().x == 12 && AIVision.MeasureNote.Contains("ground rect")
                && missing.Slots[AISlot.Mod] != null, "memory sight: first Visible measures its own camera and initializes slots");
            var snapshot = AIAgent.Cur.State;
            object Field(string name) => snapshot.GetType().GetField(name).GetValue(snapshot);
            var last = (Dictionary<Entity, (float3 pos, float t)>)Field("last");
            var old = new Dictionary<Entity, (float3 pos, float t)>(last);
            var oldSummary = AITeammates.Summary(seen);
            UnityEngine.Time.realtimeSinceStartup = 2;
            em.Put(ai, new LocalTransform { Position = new float3(7, 0, 0) });
            em.Put(host, new LocalTransform { Position = new float3(40, 0, 0) });
            cam.orthographicSize = 1;
            var names = AITeammates.NearbyNames(world, player, 7f);
            Program.Check(names.SequenceEqual(new[] { "first host(호스트)", "AI(AI)" })
                && ReferenceEquals(AITeammates.Last, seen) && AITeammates.Summary(seen) == oldSummary
                && (float)Field("at") == 1 && (Entity)Field("hostSeen") == host && (float)Field("hostSeenAt") == 1
                && ((float3)Field("hostSeenPos")).x == 11 && (string)Field("hostSeenName") == "last host"
                && old.Count == last.Count && old.All(kv => last[kv.Key].Equals(kv.Value)),
                "memory nearby: fresh names at inclusive radius; seen, at, movement and host memory unchanged");
            // 기억 SQLite B3 W2 (design-v3 2.1 W2, v2 3.2 W2 불변 시험; U5): the feed's supplier as AIExperience wires it
            // (NearbyNames(10)) asked at a run's end on this scene — the database's people near are its names, and AITeammates'
            // state, Host() and Summary are what they were before (memsql on = memsql off for the game side)
            {
                bool host0 = AITeammates.Host(world, player, out var hE0, out var hP0, out var hN0, out var hL0, out var hT0);
                string sum0 = AITeammates.Summary(seen); var at0 = (float)Field("at"); var hs0 = (Entity)Field("hostSeen");
                string db = MemProducerTests.NewDb(); var w = MemProducerTests.W(db, sync: true);
                var feed = new global::AIMemFeed(w, "claude") { NearbyNow = () => AITeammates.NearbyNames(world, player, 10f) };
                MemProducerTests.Goal(feed, 10, "s.1", "success");
                w.Stop(2000);
                var near = new List<string>();
                using (var c = global::AISqlite.Open(db, create: false, readOnly: true))
                    foreach (var r in c.Rows("SELECT en.source_id || ':' || ee.role FROM goal_runs g JOIN event_entities ee ON ee.event_id = g.end_event AND ee.role LIKE 'nearby%' JOIN entities en ON en.entity_id = ee.entity_id WHERE g.nearby_known = 1 ORDER BY ee.ord")) near.Add(r[0]);
                bool host1 = AITeammates.Host(world, player, out var hE1, out var hP1, out var hN1, out var hL1, out var hT1);
                Program.Check(near.SequenceEqual(new[] { "first host:nearby_host", "AI:nearby" }) && host0 == host1 && hE0 == hE1 && hN0 == hN1 && hL0 == hL1 && hP0.x == hP1.x && hT0 == hT1
                    && AITeammates.Summary(seen) == sum0 && ReferenceEquals(AITeammates.Last, seen) && (float)Field("at") == at0 && (Entity)Field("hostSeen") == hs0
                    && old.Count == last.Count && old.All(kv => last[kv.Key].Equals(kv.Value)),
                    $"MDB-P3 a run's end on the scene: the people near the database keeps = NearbyNames(10) ({string.Join(", ", near)}); AITeammates' seen / at / movement / host memory, Host() and Summary unchanged");
            }
            var enemy = new SeenEnemy { pos = new float3(7, 0, 0), id = "slime" };
            var next = AITeammates.Visible(world, player, new List<SeenEnemy> { enemy });
            Program.Check(next.Where(p => p.dist <= 7 && !(p.maxHealth > 0 && p.health <= 0))
                    .Select(p => p.name + (p.isAi ? "(AI)" : "(호스트)")).SequenceEqual(names)
                && next.Last().doing.StartsWith("서쪽으로 걷는 중, 휘두르는 중, 적 slime")
                && (Entity)Field("hostSeen") != host && (float)Field("at") == 2 && last[ai].t == 2,
                "memory sight: subsequent observation still sees movement, enemy and current host");
            Program.Check(AITeammates.Visible(world, Entity.Null).Count == 0 && ReferenceEquals(AITeammates.Last, next)
                && AITeammates.NearbyNames(world, Entity.Null, 10f).Count == 0,
                "memory sight: an absent observer preserves the last visible list");

            string note = AIVision.MeasureNote;
            UnityEngine.Time.realtimeSinceStartup = 3;
            // The cached view has just expired. A preview now uses the smaller camera, then a
            // real observation uses the camera after another change, with no stale preview.
            var expired = AITeammates.NearbyNames(world, player, 50f);
            Program.Check(expired.Count == 0 && MeasuredAt() == 1 && Extents().x == 12 && note == AIVision.MeasureNote,
                "memory nearby: expired cache measures the changed camera without replacing the old rectangle or note");
            cam.orthographicSize = 8;
            var refreshed = AITeammates.Visible(world, player);
            Program.Check(refreshed.Any(p => p.entity == ai) && MeasuredAt() == 3 && Extents().x == 8,
                "memory sight: a different camera after preview is remeasured at the Visible time");
            cam.Broken = true;
            UnityEngine.Time.realtimeSinceStartup = 6;
            note = AIVision.MeasureNote;
            var fallback = AITeammates.NearbyNames(world, player, 50f);
            Program.Check(fallback.Contains("unseen(호스트)") && AIPlayerSpikeMod.Errors.Count == 0
                && MeasuredAt() == 3 && Extents().x == 8 && note == AIVision.MeasureNote,
                "memory nearby: camera exception uses fallback locally and emits no error");
            var observedFallback = AITeammates.Visible(world, player);
            Program.Check(observedFallback.Any(p => p.name == "unseen") && AIPlayerSpikeMod.Errors.Count == 1
                && AIPlayerSpikeMod.Errors[0] == "vision: camera measurement failed" && MeasuredAt() == 6
                && Extents().x == 15 && Extents().y == 8.5f && AIVision.MeasureNote == "camera unavailable; fallback 30x17 tiles",
                "memory sight: Visible still logs the camera failure once and publishes its fallback");
            var emptyRoom = new World();
            var alone = emptyRoom.EntityManager.New();
            emptyRoom.EntityManager.Put(alone, new PlayerGhost { onlineName = "alone" });
            emptyRoom.EntityManager.Put(alone, new LocalTransform());
            UnityEngine.Time.realtimeSinceStartup = 9;
            Program.Check(AITeammates.Visible(emptyRoom, alone).Count == 0 && MeasuredAt() == 6
                && AIPlayerSpikeMod.Errors.Count == 1, "memory sight: only the observer is present, so no camera measurement or error is published");
            cam.Broken = false;
        }
    }
}
