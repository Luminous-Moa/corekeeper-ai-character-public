// 모드성능2 R1 P2 (design-2.md 3-①, impl-4.md): the stand-ins the cut breakables scan (BreakablesSteps' entity loop) and
// AIFoodSource.Visible run on — the current text and the 254a5837 text (srccut/SrcCut.cs → obj/srccut.g.cs, namespace BrkScene) —
// and the scene: random worlds of objects in and out of view, scanned by both. The results must be the same; the current one reads
// the drop text, the name and the food facts only of objects in view.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using BrkScene.Unity.Entities;
using BrkScene.Unity.Collections;
using BrkScene.Unity.Transforms;

namespace BrkScene.Unity.Collections
{
    public enum Allocator { Temp }
    public struct NativeArray<T> : IDisposable
    {
        private readonly T[] _a;
        public NativeArray(T[] a) { _a = a; }
        public int Length => _a.Length;
        public T this[int i] => _a[i];
        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_a).GetEnumerator();
        public void Dispose() { }
    }
}
namespace BrkScene.Unity.Transforms { public struct LocalTransform { public float3 Position; } }
namespace BrkScene.Unity.Entities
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
    public sealed class EntityQuery : IDisposable
    {
        private readonly List<Entity> _rows;
        public EntityQuery(List<Entity> rows) { _rows = rows; }
        public NativeArray<Entity> ToEntityArray(Allocator _) => new NativeArray<Entity>(_rows.ToArray());
        public void Dispose() { }
    }
    public sealed class EntityManager
    {
        private readonly List<Entity> _all = new List<Entity>();
        private readonly Dictionary<(Entity, Type), object> _data = new Dictionary<(Entity, Type), object>();
        public Entity New() { var e = new Entity { Index = _all.Count + 1 }; _all.Add(e); return e; }
        public void Put<T>(Entity e, T v) => _data[(e, typeof(T))] = v;
        public bool HasComponent<T>(Entity e) => _data.ContainsKey((e, typeof(T)));
        public bool HasBuffer<T>(Entity e) => _data.ContainsKey((e, typeof(T)));
        public bool IsComponentEnabled<T>(Entity e) => true;
        public T GetComponentData<T>(Entity e) => (T)_data[(e, typeof(T))];
        public EntityQuery CreateEntityQuery(params ComponentType[] all) => new EntityQuery(_all.Where(e => all.All(c => _data.ContainsKey((e, c.T)))).ToList());
        public List<Entity> All => _all;
    }
    public sealed class World { public readonly EntityManager EntityManager = new EntityManager(); }
}

namespace BrkScene
{
    public enum ObjectID { None = 0, Wood = 1, Fiber = 2, HeartBerry = 3, Mushroom = 4, WoodenBox = 10, WoodenFence = 11, Crate = 12, Pot = 13, HeartBerryPlant = 14, CopperOreBoulder = 15, WoodenWorkBench = 16, BigRootObject = 17, Grave = 18 }
    public struct ObjectDataCD { public ObjectID objectID; }
    public struct HealthCD { public int health; }
    public struct DamageReductionCD { public int reduction; }
    public struct PlantCD { public ObjectID harvest; }
    public struct HasFinishedGrowingCD { }
    public struct PickUpItemCD { } public struct EnemyCD { } public struct PlayerGhost { } public struct TileCD { } public struct PlayerGraveCD { }
    public struct CanCraftObjectsBuffer { } public struct DestructibleObjectCD { } public struct RootCD { } public struct GrowingCD { }
    public struct Info { public bool plant, ripe; public ObjectID harvest, food; public int n, hunger; public string how; }

    // what the scan calls, counted (the expensive ones: the drop text, the food facts, the crop tests)
    public static class Calls { public static int Text, Of, Foreign, OwnPlot, Known; public static void Reset() { Text = Of = Foreign = OwnPlot = Known = 0; } }
    public static class AIDrops
    {
        public static readonly HashSet<int> Learned = new HashSet<int>();
        public static bool Known(int source) { Calls.Known++; return Learned.Contains(source); }
        public static string Text(int source) { Calls.Text++; return Learned.Contains(source) ? $"관찰 {source % 5 + 1}번: {(ObjectID)(source % 3 + 1)} 1번(합 2개)" : ""; }
        public static bool GivesLikely(int source, ObjectID item) => Learned.Contains(source) && (source + (int)item) % 2 == 0;
        public static List<ObjectID> Likely(int source) { var l = new List<ObjectID>(); if (Learned.Contains(source)) l.Add((ObjectID)(source % 3 + 1)); return l; }
    }
    public static class AIFoodSource
    {
        public static Info Of(World server, Entity e, ObjectID id)
        {
            Calls.Of++;
            var em = server.EntityManager; var r = new Info();
            if (em.HasComponent<PlantCD>(e))
            {
                r.plant = true; r.harvest = em.GetComponentData<PlantCD>(e).harvest; r.ripe = em.HasComponent<HasFinishedGrowingCD>(e);
                if (r.ripe && r.harvest != ObjectID.None) { r.food = r.harvest; r.n = 2; r.hunger = 5; r.how = $"다 자란 {id}(열매가 보임)"; }
                else r.how = r.ripe ? $"다 자란 {id}" : $"덜 자란 {id}(아직 열매 없음)";
                return r;
            }
            if (id == ObjectID.Mushroom) { r.food = id; r.n = 1; r.hunger = 3; r.how = $"땅에 난 {id}"; }
            return r;
        }
    }
    public static class AIFarm
    {
        public static readonly HashSet<int2> Plots = new HashSet<int2>();
    }
    // 밭 공용 (2026-11-28): a crop still growing on dug-up ground (Plots stands for the dug tiles here)
    public static class AIFarmPlotBook
    {
        public static bool FieldUnripe(World server, Entity e)
        {
            var em = server.EntityManager; Calls.OwnPlot++;
            if (!em.HasComponent<PlantCD>(e) && !em.HasComponent<GrowingCD>(e)) return false;
            return !em.HasComponent<HasFinishedGrowingCD>(e) && AIFarm.Plots.Contains(AIBody.TileOf(em.GetComponentData<LocalTransform>(e).Position));
        }
    }
    public static class AIBody { internal static int2 TileOf(float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z)); }
    public static class AIVision
    {
        public static float2 Half = new float2(15f, 8.5f);
        public static bool CanSee(float3 aiPos, float2 point) { float2 d = math.abs(point - aiPos.xz); return d.x <= Half.x && d.y <= Half.y; }
    }
    public static class AIPathBreak { public static bool Unbreakable(int reduction) => reduction >= 99999999; }
    // 첫채집 (2026-11-27): the rare find groups — none of this scene's kinds is one, so the scan is the 254a5837 one (BV1)
    // the groups are empty in the BV scenes (the scan is the 254a5837 one there); the FirstPick scene fills them
    public static class AIRareKinds
    {
        public static readonly HashSet<ObjectID> Pick = new HashSet<ObjectID>(), Tell = new HashSet<ObjectID>();
        public static readonly Dictionary<ObjectID, ObjectID> Give = new Dictionary<ObjectID, ObjectID>(), Ore = new Dictionary<ObjectID, ObjectID>(), Also = new Dictionary<ObjectID, ObjectID>();
        public static void Clear() { Pick.Clear(); Tell.Clear(); Give.Clear(); Ore.Clear(); Also.Clear(); }
        public static ObjectID TellAlso(ObjectID id) => Also.TryGetValue(id, out var v) ? v : ObjectID.None;
        public static bool PickFarm(ObjectID id) => Pick.Contains(id);
        public static bool TellOnly(ObjectID id) => Tell.Contains(id);
        public static ObjectID TellGive(ObjectID id) => Give.TryGetValue(id, out var v) ? v : ObjectID.None;
        public static ObjectID OreOf(ObjectID id) => Ore.TryGetValue(id, out var v) ? v : ObjectID.None;
    }
    public static class AIMemory
    {
        public static bool NoDamageAt(ObjectID id, float3 p, out long when) { when = 1000 + (long)p.x; return ((int)p.x + (int)id) % 11 == 0; }
        public static string Ago(long unix) => $"{unix}초 전";
    }
    public static class AIFood { public static string Meaning(int h) => h < 30 ? "배고픔" : "괜찮음"; }
    public sealed class Obs { public float3 pos; public int hunger; }
    public static partial class FoodNow { static Info Of(World server, Entity e, ObjectID id) => AIFoodSource.Of(server, e, id); }
    public static partial class FoodOld { static Info Of(World server, Entity e, ObjectID id) => AIFoodSource.Of(server, e, id); }

    public sealed partial class Build
    {
        public World server; public Entity player; public Obs o; public List<ObjectID> wanted = new List<ObjectID>(); public bool gatherOre, foodNeed;
        public ObjectID gatherGoalItem; public bool nonExploreVisible;
        // the scan as it is: its rows hold no text (the drop words and the why the 254a5837 scan built had no reader left)
        public List<(float d, Entity e, ObjectID id, float3 p, int hp, bool prog, List<ObjectID> gives, bool hunger)> brk
            = new List<(float d, Entity e, ObjectID id, float3 p, int hp, bool prog, List<ObjectID> gives, bool hunger)>();
        // the 254a5837 scan's rows, with the texts it built (srccut writes its brk.Add as brkOld.Add)
        public List<(float d, Entity e, ObjectID id, float3 p, int hp, string drop, bool prog, string why, List<ObjectID> gives, bool hunger)> brkOld
            = new List<(float d, Entity e, ObjectID id, float3 p, int hp, string drop, bool prog, string why, List<ObjectID> gives, bool hunger)>();
        string NeedsText(List<ObjectID> w) => string.Join(", ", w);
        public List<string> blocks = new List<string>();   // 첫채집 Q1: the ordered ore boulder's note
        // what the two scans are compared by: every value a reader uses (the order, the object, the place, the goal / food marks, what it gives)
        public string Rows() => string.Join("\n", brk.Select(b => $"{b.d:R}|{b.e.Index}|{b.id}|{b.p}|{b.hp}|{b.prog}|{string.Join("+", b.gives)}|{b.hunger}"));
        public string RowsOld() => string.Join("\n", brkOld.Select(b => $"{b.d:R}|{b.e.Index}|{b.id}|{b.p}|{b.hp}|{b.prog}|{string.Join("+", b.gives)}|{b.hunger}"));
    }

    // 첫채집 검수 중요 4 (2026-11-27): the breakables scan as it is, with the rare find groups filled — Pot plays a host-kept kind
    // (destructible, gives Fiber when broken), Crate a grind material (no destructible mark), CopperOreBoulder an ore boulder (its ore:
    // Mushroom here). One of each in view of the AI at (0,0); the rows and the blocks say what is offered.
    internal static class FirstPickScene
    {
        static World Scene(out Entity player, out Entity pot, out Entity crate, out Entity boulder)
        {
            var w = new World(); var em = w.EntityManager;
            player = em.New(); em.Put(player, new ObjectDataCD()); em.Put(player, new LocalTransform { Position = float3.zero }); em.Put(player, new HealthCD { health = 100 });
            pot = em.New(); em.Put(pot, new ObjectDataCD { objectID = ObjectID.Pot }); em.Put(pot, new LocalTransform { Position = new float3(3, 0, 0) }); em.Put(pot, new HealthCD { health = 150 }); em.Put(pot, new DestructibleObjectCD());
            crate = em.New(); em.Put(crate, new ObjectDataCD { objectID = ObjectID.Crate }); em.Put(crate, new LocalTransform { Position = new float3(0, 0, 3) }); em.Put(crate, new HealthCD { health = 1 });
            boulder = em.New(); em.Put(boulder, new ObjectDataCD { objectID = ObjectID.CopperOreBoulder }); em.Put(boulder, new LocalTransform { Position = new float3(-3, 0, 0) }); em.Put(boulder, new HealthCD { health = 12960480 }); em.Put(boulder, new DamageReductionCD { reduction = 99999999 });
            return w;
        }
        static Build Scan(bool groups, bool gather, params ObjectID[] want)
        {
            AIRareKinds.Clear(); AIDrops.Learned.Clear(); AIFarm.Plots.Clear();
            if (groups) { AIRareKinds.Tell.Add(ObjectID.Pot); AIRareKinds.Tell.Add(ObjectID.CopperOreBoulder); AIRareKinds.Give[ObjectID.Pot] = ObjectID.Fiber; AIRareKinds.Also[ObjectID.Pot] = ObjectID.HeartBerry; AIRareKinds.Ore[ObjectID.CopperOreBoulder] = ObjectID.Mushroom; AIRareKinds.Pick.Add(ObjectID.Crate); }
            AIDrops.Learned.Add((int)ObjectID.Pot);   // a learned drop of the pot: Wood (GivesLikely(13, Wood) — (13 + 1) even) and the drop text's item
            var w = Scene(out var player, out _, out _, out _);
            var b = new Build { server = w, player = player, o = new Obs { pos = float3.zero, hunger = 90 }, wanted = new List<ObjectID>(want), gatherOre = gather && want.Length > 0, foodNeed = false };
            var ents = w.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<ObjectDataCD>(), ComponentType.ReadOnly<LocalTransform>(), ComponentType.ReadOnly<HealthCD>()).ToEntityArray(Allocator.Temp);
            b.ScanNow(ents);
            AIRareKinds.Clear(); AIDrops.Learned.Clear();
            return b;
        }
        static bool Has(Build b, ObjectID id) => b.brk.Exists(x => x.id == id);
        static bool Prog(Build b, ObjectID id) => b.brk.Exists(x => x.id == id && x.prog);
        internal static void Run()
        {
            var off = Scan(false, false);
            Program.Check(Has(off, ObjectID.Pot) && !Has(off, ObjectID.Crate) && !Has(off, ObjectID.CopperOreBoulder),
                "FP9a without the groups (the 254a5837 scan): the destructible pot is offered, the unmarked crate and the boulder are not");
            var none = Scan(true, false);
            Program.Check(!Has(none, ObjectID.Pot) && Has(none, ObjectID.Crate) && none.blocks.Count == 0 && none.brk.Find(x => x.id == ObjectID.Crate).gives.Contains(ObjectID.Crate),
                "FP9b no goal: the host-kept kind is not offered (break or dig); the grind material is, giving itself; no note");
            var self = Scan(true, true, ObjectID.Pot); var give = Scan(true, true, ObjectID.Fiber);
            Program.Check(Prog(self, ObjectID.Pot) && Prog(give, ObjectID.Pot),
                "FP9c a goal wanting the host-kept object or the item it gives opens it, as goal work");
            // 재검수 N1: wanted holds a craft / preparation / smelt material too (AIBrain.Prep WantedItems) — what a goal wants opens it,
            // whoever set it; here the item it gives wanted beside another goal item, as a craft chain's short material is
            var craftMat = Scan(true, true, ObjectID.Wood, ObjectID.Fiber);
            Program.Check(Prog(craftMat, ObjectID.Pot), "FP9g 재검수 N1: the item it gives wanted as a material (beside the goal's own item) opens it as well");
            // 재검수 N2: another name of it (AmberLarva for the amber boulder; HeartBerry plays it here) opens it
            var also = Scan(true, true, ObjectID.HeartBerry);
            Program.Check(Prog(also, ObjectID.Pot), "FP9h 재검수 N2: a goal naming the other item of it (호박 애벌레 = AmberLarva for AmberLarva2's boulder) opens it");
            var learned = Scan(true, true, ObjectID.Wood);
            Program.Check(!Has(learned, ObjectID.Pot), "FP9d 차단 1 좁힘: a goal for an item the object only gave as a learned drop does not open it (버섯 캐 와 never opens a giant mushroom)");
            var pickGoal = Scan(true, true, ObjectID.Crate);
            Program.Check(Prog(pickGoal, ObjectID.Crate), "FP9e a gather goal for the grind material makes its break goal work");
            var ore = Scan(true, true, ObjectID.Mushroom); var oreSelf = Scan(true, true, ObjectID.CopperOreBoulder);
            Program.Check(!Has(ore, ObjectID.CopperOreBoulder) && ore.blocks.Count == 1 && ore.blocks[0].Contains("드릴이 필요") && oreSelf.blocks.Count == 1 && !Has(oreSelf, ObjectID.CopperOreBoulder),
                $"FP9f an ore boulder a goal wants (its ore, or itself): never offered, the drill note once [{string.Join(" | ", ore.blocks)}]");

            // D2 blocking grave break: offered only on explicit Gather goal for Grave (never via craft-prep wanted or other goals)
            var gw = new World(); var gem = gw.EntityManager;
            var gp = gem.New(); gem.Put(gp, new ObjectDataCD()); gem.Put(gp, new LocalTransform { Position = float3.zero }); gem.Put(gp, new HealthCD { health = 100 });
            var ge = gem.New(); gem.Put(ge, new ObjectDataCD { objectID = ObjectID.Grave }); gem.Put(ge, new LocalTransform { Position = new float3(2, 0, 0) }); gem.Put(ge, new HealthCD { health = 20 }); gem.Put(ge, new PlayerGraveCD());
            var gents = gem.CreateEntityQuery(ComponentType.ReadOnly<ObjectDataCD>(), ComponentType.ReadOnly<LocalTransform>(), ComponentType.ReadOnly<HealthCD>()).ToEntityArray(Allocator.Temp);
            var gNo = new Build { server = gw, player = gp, o = new Obs { pos = float3.zero, hunger = 90 }, wanted = new List<ObjectID> { ObjectID.Grave }, gatherOre = true, gatherGoalItem = ObjectID.Wood };
            gNo.ScanNow(gents);
            var gYes = new Build { server = gw, player = gp, o = new Obs { pos = float3.zero, hunger = 90 }, wanted = new List<ObjectID> { ObjectID.Grave }, gatherOre = true, gatherGoalItem = ObjectID.Grave };
            gYes.ScanNow(gents);
            Program.Check(!Has(gNo, ObjectID.Grave) && !gNo.nonExploreVisible
                && Prog(gYes, ObjectID.Grave) && gYes.nonExploreVisible && gYes.brk.Find(x => x.id == ObjectID.Grave).gives.Contains(ObjectID.Grave),
                "FP9i D2: PlayerGrave break offered and marked visible only for explicit gather Goal.item match, never for wanted-only or other goals");
        }
    }

    internal static class ScanTests
    {
        static readonly ObjectID[] Ids = { ObjectID.WoodenBox, ObjectID.WoodenFence, ObjectID.Crate, ObjectID.Pot, ObjectID.HeartBerryPlant, ObjectID.CopperOreBoulder, ObjectID.WoodenWorkBench, ObjectID.BigRootObject, ObjectID.Mushroom, ObjectID.Grave };
        static World MakeWorld(System.Random r, int n, out Entity player, out int inView, float3 me)
        {
            var w = new World(); var em = w.EntityManager;
            player = em.New(); em.Put(player, new ObjectDataCD()); em.Put(player, new LocalTransform { Position = me }); em.Put(player, new HealthCD { health = 100 });
            inView = 0;
            for (int i = 0; i < n; i++)
            {
                var e = em.New(); var id = Ids[r.Next(Ids.Length)];
                var p = new float3(me.x + (float)(r.NextDouble() * 120 - 60), 0, me.z + (float)(r.NextDouble() * 80 - 40));
                if (AIVision.CanSee(me, p.xz)) inView++;
                em.Put(e, new ObjectDataCD { objectID = id }); em.Put(e, new LocalTransform { Position = p }); em.Put(e, new HealthCD { health = r.Next(12) == 0 ? 0 : 10 + r.Next(90) });
                int k = r.Next(40);
                if (k == 0) em.Put(e, new PlayerGhost()); else if (k == 1) em.Put(e, new EnemyCD()); else if (k == 2) em.Put(e, new TileCD()); else if (k == 3) em.Put(e, new PickUpItemCD());
                if (id == ObjectID.Grave) em.Put(e, new PlayerGraveCD());
                if (id == ObjectID.WoodenWorkBench) em.Put(e, new CanCraftObjectsBuffer());
                if (id == ObjectID.WoodenBox || id == ObjectID.Crate || id == ObjectID.Pot || id == ObjectID.WoodenFence && r.Next(2) == 0) em.Put(e, new DestructibleObjectCD());
                if (id == ObjectID.BigRootObject) em.Put(e, new RootCD());
                if (id == ObjectID.HeartBerryPlant) { em.Put(e, new PlantCD { harvest = r.Next(3) == 0 ? ObjectID.None : ObjectID.HeartBerry }); if (r.Next(2) == 0) em.Put(e, new HasFinishedGrowingCD()); if (r.Next(3) == 0) em.Put(e, new GrowingCD()); if (r.Next(3) == 0) AIFarm.Plots.Add(AIBody.TileOf(p)); }
                if (id == ObjectID.CopperOreBoulder) em.Put(e, new DamageReductionCD { reduction = r.Next(2) == 0 ? 99999999 : 5 });
            }
            return w;
        }

        internal static void Run()
        {
            var r = new System.Random(20261124);
            int worlds = 0, rows = 0, diff = 0, visRows = 0, visDiff = 0; string first = null;
            long nowText = 0, oldText = 0, nowOf = 0, oldOf = 0, visNowOf = 0, visOldOf = 0, seen = 0, all = 0;
            bool nowWithinView = true, visWithin = true;
            for (int k = 0; k < 400; k++)
            {
                AIDrops.Learned.Clear(); AIFarm.Plots.Clear();
                foreach (var id in Ids) if (r.Next(2) == 0) AIDrops.Learned.Add((int)id);
                var me = new float3(r.Next(-50, 50), 0, r.Next(-50, 50));
                var w = MakeWorld(r, r.Next(0, 300), out var player, out int inView, me);
                var wanted = new List<ObjectID>(); if (r.Next(2) == 0) wanted.Add(ObjectID.Wood); if (r.Next(3) == 0) wanted.Add(ObjectID.HeartBerry); if (r.Next(3) == 0) wanted.Add(ObjectID.Fiber);
                bool gather = r.Next(3) != 0, food = r.Next(2) == 0; int hunger = r.Next(100);
                Build B() => new Build { server = w, player = player, o = new Obs { pos = me, hunger = hunger }, wanted = new List<ObjectID>(wanted), gatherOre = gather, foodNeed = food };
                var ents = w.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<ObjectDataCD>(), ComponentType.ReadOnly<LocalTransform>(), ComponentType.ReadOnly<HealthCD>()).ToEntityArray(Allocator.Temp);
                var a = B(); Calls.Reset(); a.ScanOld(ents); oldText += Calls.Text; oldOf += Calls.Of;
                var b = B(); Calls.Reset(); b.ScanNow(ents); nowText += Calls.Text; nowOf += Calls.Of;
                if (Calls.Of > inView || Calls.Text > inView) nowWithinView = false;
                worlds++; rows += b.brk.Count; seen += inView; all += ents.Length;
                if (a.RowsOld() != b.Rows()) { diff++; if (first == null) first = $"world {k}:\nold {a.RowsOld()}\nnew {b.Rows()}"; }
                Calls.Reset(); var vo = FoodOld.Visible(w, player, me, int.MaxValue); visOldOf += Calls.Of;
                Calls.Reset(); var vn = FoodNow.Visible(w, player, me, int.MaxValue); visNowOf += Calls.Of; if (Calls.Of > inView) visWithin = false;
                string S(List<(Entity e, ObjectID id, float3 pos, float dist, Info info, string how)> l) => string.Join(";", l.Select(x => $"{x.e.Index}|{x.id}|{x.pos}|{x.dist:R}|{x.info.food}|{x.info.plant}|{x.info.ripe}|{x.how}"));
                visRows += vn.Count; if (S(vo) != S(vn)) visDiff++;
            }
            Program.Check(diff == 0 && rows > 1000,
                $"BV1. the breakables scan as it is = as it was at 254a5837 on {worlds} random worlds ({all} objects, {seen} in view, {rows} rows: goal / food marks, gives, hunger, order — the drop text and the why it built then had no reader and are not built now){(first == null ? "" : " — first difference " + first)}");
            Program.Check(nowWithinView && nowText == 0 && oldText > 0 && nowOf < oldOf / 2,
                $"BV2. no drop text is built by the scan, and the food facts are read only for objects in view: drop text {nowText} (was {oldText}), food facts {nowOf} (was {oldOf})");
            Program.Check(visDiff == 0 && visRows > 300 && visWithin && visNowOf < visOldOf / 2,
                $"BV3. AIFoodSource.Visible as it is = as it was on the same worlds ({visRows} food sources), its food facts read only in view: {visNowOf} (was {visOldOf})");
        }
    }
}
