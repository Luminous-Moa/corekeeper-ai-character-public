// Only Unity/ECS, game data and input boundaries (as Tools/life-cook-tests). The smelt options, checks, ledger, skill and
// reports are the linked production AISmelt.cs and Core/AISmeltRules.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
namespace Unity.Collections { public enum Allocator { Temp } }
namespace Unity.Transforms { public struct LocalTransform { public float3 Position; } }
namespace Unity.Mathematics {
 public struct int2 { public int x,y; public int2(int a,int b){x=a;y=b;} }
 public struct float2 {public float x,y;public float2(float a,float b){x=a;y=b;}}
 public struct float3 {public float x,y,z;public float3(float a,float b,float c){x=a;y=b;z=c;}public float2 xz=>new float2(x,z);}
 public static class math { public static int min(int a,int b)=>Math.Min(a,b);public static int max(int a,int b)=>Math.Max(a,b);public static float distance(float2 a,float2 b)=>(float)Math.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)); }
}
namespace Unity.Entities {
 public struct Entity : IEquatable<Entity> {public int Index,Version;public static Entity Null=>default;public bool Equals(Entity o)=>Index==o.Index&&Version==o.Version;public override bool Equals(object o)=>o is Entity e&&Equals(e);public override int GetHashCode()=>HashCode.Combine(Index,Version);public static bool operator==(Entity a,Entity b)=>a.Equals(b);public static bool operator!=(Entity a,Entity b)=>!a.Equals(b);}
 public struct BlobAssetReference<T> {public T Value;}
 public struct ComponentType {public Type Type;public static ComponentType ReadOnly<T>()=>new ComponentType{Type=typeof(T)};}
 public sealed class DynamicBuffer<T> : List<T> {public int Length=>Count;}
 public sealed class EntityArray:List<Entity>,IDisposable {public void Dispose(){}}
 public sealed class EntityQuery:IDisposable {readonly EntityManager em;readonly ComponentType[] types;public EntityQuery(EntityManager e,ComponentType[] t){em=e;types=t;}public EntityArray ToEntityArray(Unity.Collections.Allocator a){var l=new EntityArray();l.AddRange(em.All.Where(e=>!em.Prefab.Contains(e)&&types.All(t=>em.Has(e,t.Type))));return l;}public int CalculateEntityCount()=>ToEntityArray(default).Count;public T GetSingleton<T>()=>em.GetComponentData<T>(ToEntityArray(default)[0]);public void Dispose(){}}
 public sealed class EntityManager {readonly Dictionary<(Entity,Type),object> values=new Dictionary<(Entity,Type),object>();public readonly List<Entity> All=new List<Entity>();public readonly HashSet<Entity> Prefab=new HashSet<Entity>();public Entity New(){var e=new Entity{Index=All.Count+1,Version=1};All.Add(e);return e;}public bool Has(Entity e,Type t)=>values.ContainsKey((e,t));public bool Exists(Entity e)=>All.Contains(e);public bool HasComponent<T>(Entity e)=>Has(e,typeof(T));public bool HasBuffer<T>(Entity e)=>Has(e,typeof(DynamicBuffer<T>));public T GetComponentData<T>(Entity e)=>(T)values[(e,typeof(T))];public DynamicBuffer<T> GetBuffer<T>(Entity e,bool readOnly=false)=>(DynamicBuffer<T>)values[(e,typeof(DynamicBuffer<T>))];public void Set<T>(Entity e,T v)=>values[(e,typeof(T))]=v;public DynamicBuffer<T> Buffer<T>(Entity e,params T[] v){var b=new DynamicBuffer<T>();b.AddRange(v);Set(e,b);return b;}public EntityQuery CreateEntityQuery(params ComponentType[] types)=>new EntityQuery(this,types);}
 public sealed class World {public EntityManager EntityManager=new EntityManager();}
}
namespace Inventory { public sealed class Placeholder {} }

// ---- game data
public enum ObjectID { None, CopperOre, CopperBar, TinOre, TinBar, Furnace, WoodenWorkBench, WoodPlank, Wood, CopperMiningPick, Chest, Glass, Coal, Mushroom, Clay, Brick }
public enum ObjectCategoryTag { None, Food }
public struct ObjectCategoryTagsCD { public ulong tagsBitMask; public static bool HasTag(ulong tags, ObjectCategoryTag tag) => (tags & (1UL << (int)tag)) != 0; }
public struct CraftingSettings { public ObjectCategoryTag canOnlyUseAnyMaterialsWithTag; }
public enum CraftingType { Simple, ProcessResources, Cooking, Cattle }
public struct CraftingCD { public CraftingType craftingType; public int outputSlotIndex; public static bool IsProcessAutoCrafter(CraftingType t) => t == CraftingType.ProcessResources || t == CraftingType.Cooking; }
public struct CanCraftObjectsBuffer { public ObjectID objectID; public int amount; public float craftingTimeOverride; }
public struct CraftingObject { public ObjectID objectID; public int amount; }
public sealed class ObjectInfo { public bool isStackable = true; public int initialAmount = 1; public CraftingSettings craftingSettings; public List<CraftingObject> requiredObjectsToCraft = new List<CraftingObject>(); public float craftingTime; }
public static class PugDatabase
{
    public struct PugDatabaseBank {} public struct DatabaseBankCD { public BlobAssetReference<PugDatabaseBank> databaseBankBlob; }
    public static readonly Dictionary<ObjectID, Entity> Prefabs = new Dictionary<ObjectID, Entity>();
    public static readonly Dictionary<ObjectID, ObjectInfo> Infos = new Dictionary<ObjectID, ObjectInfo>();
    public static Entity GetPrimaryPrefabEntity(ObjectID id, BlobAssetReference<PugDatabaseBank> bank, int variation = 0) => Prefabs.TryGetValue(id, out var p) ? p : Entity.Null;
    public static ObjectInfo GetObjectInfo(ObjectID id, int variation = 0) => Infos.TryGetValue(id, out var i) ? i : new ObjectInfo();
}
public struct ObjectDataCD { public ObjectID objectID; public int amount, variation, variationUpdateCount; }
public struct ContainedObjectsBuffer { public ObjectDataCD objectData; public int auxDataIndex; public ObjectID objectID => objectData.objectID; public int amount => objectData.amount; public int variation => objectData.variation; public bool EqualsIgnoreAmount(ContainedObjectsBuffer b) => objectID == b.objectID && variation == b.variation && auxDataIndex == b.auxDataIndex; }
public struct InventoryBuffer { public int startIndex, size; public bool objectsGetLockedInPlace, canOnlyContainOneItemPerSlot; }
public struct PlayerGhost {}
public struct CraftingTimerSlotBuffer { public float timeLeftToCraft; }

// ---- mod boundaries (Unity side, not smelt policy)
public static class AISlot { public const int Smelt = 21; }
public sealed class AIAgent { public string Name = "test"; public static AIAgent Cur = new AIAgent(); readonly Dictionary<int, object> s = new Dictionary<int, object>(); public T Get<T>(int key) where T : class, new() { if (!s.ContainsKey(key)) s[key] = new T(); return (T)s[key]; } }
public static class AIPlayerSpikeMod { public static readonly List<string> Logs = new List<string>(); public static void Log(string s) => Logs.Add(s); public static void LogError(string s, Exception e) => Logs.Add("ERROR " + s + " " + e); public static void Reply(string s) {} }
public static class AIMemory
{
    public sealed class Data { public string[] smeltText; public long[] smeltNum; }
    public struct Station { public ObjectID id; public int2 tile; public long seenUnix; public bool placed; }
    public static readonly List<Station> Stations = new List<Station>();
    public static List<Station> RememberedStations(float3 pos) => Stations.Where(s => !AIVision.CanSee(pos, s.tile)).ToList();
    public static void MarkDirty() {}
}
public sealed class AIObservation { public float3 pos; }
public sealed class AIGoal { public GoalKind kind; public string mode = "", where = "", source = ""; public ObjectID item; public int count; public string Text => $"{kind} {mode} {item} {count}"; }   // source / Text: 재실기 N7 (AISmelt.UnusedAfterStep)
public static class AIGoals { public static AIGoal Goal = new AIGoal(); public static int GoalRevision; }
public static class AIVision { public static bool Visible = true; public static bool CanSee(float3 a, float2 b) => Visible; public static bool CanSee(float3 a, int2 b) => Visible; }
public static class AIBody
{
    public static AISkill Current;
    public static float3 Pos(World w, Entity p) => w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(p).Position;
    public static int2 TileOf(float3 p) => new int2((int)p.x, (int)p.z);
    public static float2 DirTo(float3 p, float2 d) => new float2(d.x - p.x, d.y - p.z);
}
public static class AIInventory
{
    public static string Gate(World w, Entity p) => null;
    public static int MainStart(World w, Entity p) => 0;
    public static int MainEnd(World w, Entity p) => w.EntityManager.GetBuffer<InventoryBuffer>(p)[0].size;
    public static bool Read(World w, Entity p, int i, out ContainedObjectsBuffer x) { x = default; if (!w.EntityManager.HasBuffer<ContainedObjectsBuffer>(p)) return false; var b = w.EntityManager.GetBuffer<ContainedObjectsBuffer>(p); if (i < 0 || i >= b.Count) return false; x = b[i]; return true; }
    public static string SlotAllows(World w, Entity p, int i, ContainedObjectsBuffer x) => null;
    public static ObjectInfo Info(ContainedObjectsBuffer x) => x.objectID == ObjectID.None ? null : PugDatabase.GetObjectInfo(x.objectID);
    public static bool Identity(ContainedObjectsBuffer a, ContainedObjectsBuffer b) => a.objectID == b.objectID && a.variation == b.variation && a.auxDataIndex == b.auxDataIndex;
    public static int Quantity(ContainedObjectsBuffer x) => x.objectID == ObjectID.None ? 0 : x.amount;
}
public sealed class Plan { public List<int2> path = new List<int2> { default, default }; public float EstimatedSeconds = 7; }
public static class AIApproach
{
    public static Plan FirstCached(World w, Entity p, IList<int2> t, out int2 st, out string why) { st = t.Count > 0 ? t[0] : default; why = t.Count > 0 ? "" : "no stand"; return t.Count > 0 ? new Plan() : null; }
    public static AICandidate WalkCandidate(int2 tile, string label, bool progress, string text) => new AICandidate { kind = "dig", key = $"dig:{tile.x},{tile.y}", desc = text, progress = progress };
}
public static class AIBase
{
    public const float ChestReach = 2;
    public static int ButtonChestNotes;   // 사실 수정 2026-11-09: a confirmed put reads the nearby remembered chests again
    public static void NoteButtonChests(World server, Entity player, Entity station) { ButtonChestNotes++; }
    public sealed class ChestMem { public ObjectID id; public int2 tile; public long openedUnix; public Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>(); }
    public static readonly List<ChestMem> Remembered = new List<ChestMem>();
    public static List<ChestMem> OwnChests() => new List<ChestMem>(Remembered);
}
public static class AIPlanner
{
    public static readonly List<PlanStep> Rest = new List<PlanStep>(); public static List<PlanStep> PlanRest() => new List<PlanStep>(Rest);
    // 공용생활 커밋 6–7 (검수 impl-2 9): the running plan the take split reads (none here: inPlan false) and the events it says
    public sealed class State { public AIPlanQueue Plan = new AIPlanQueue(); }
    public static State Cur = new State();
    public static readonly List<string> Events = new List<string>(); public static void AddEvent(string text, bool now = false) => Events.Add(text);
}
public struct MoveRequest { public Entity From, To; public int FromSlot, ToSlot, Cursor, N; }
public struct CraftActionData { public Entity craftingEntity, playerEntity; public int multiplier, recipeIndex; public bool mod1; }
public static class Create
{
    public static MoveRequest MoveOrDropAmount(Entity f, int fs, Entity t, int ts, int cursor, int n, float3 pos) => new MoveRequest { From = f, FromSlot = fs, To = t, ToSlot = ts, Cursor = cursor, N = n };
    public static CraftActionData ActivateRecipeSlot(Entity craftingEntity, Entity playerEntity, int multiplier, bool mod1, int recipeIndex) => new CraftActionData { craftingEntity = craftingEntity, playerEntity = playerEntity, multiplier = multiplier, mod1 = mod1, recipeIndex = recipeIndex };
}
public static class AICraft
{
    public static readonly Queue<MoveRequest> Requests = new Queue<MoveRequest>();
    public static readonly Queue<CraftActionData> Presses = new Queue<CraftActionData>();
    // the chests the server's button uses (any entity in this list within 10 tiles of the station; the real set is AICraft.CraftChests)
    public static readonly List<Entity> Chests = new List<Entity>();
    public static List<Entity> CraftChests(World w, Entity p, Entity station)
    {
        var em = w.EntityManager; var c = em.GetComponentData<Unity.Transforms.LocalTransform>(station).Position;
        return Chests.Where(e => math.distance(em.GetComponentData<Unity.Transforms.LocalTransform>(e).Position.xz, c.xz) <= 10f).ToList();
    }
    public static int ChestMaterialCount(World w, Entity p, Entity station, ObjectID id) => CraftChests(w, p, station).Sum(e => w.EntityManager.GetBuffer<ContainedObjectsBuffer>(e).Where(x => x.objectID == id).Sum(x => x.amount));
    public static bool QueueInventoryChange(World w, Entity p, MoveRequest request) { Requests.Enqueue(request); return true; }
    public static bool QueueCraftAction(World w, Entity p, CraftActionData data, out int postedTick, out string why) { postedTick = 1; why = "UIActionBuffer"; Presses.Enqueue(data); return true; }
    public static List<int2> StandTilesFor(World w, Entity p, AIMemory.Station s) => new List<int2> { new int2(s.tile.x + 1, s.tile.y) };
    public static List<ObjectID> HandRecipes(World w, Entity p) => new List<ObjectID> { ObjectID.WoodenWorkBench };
}
public enum NavStatus { Arrived, Failed, Moving }
public sealed class AINavigator { public string FailReason = ""; public void Start(World w, Entity p, int2 tile, float reach, float now, Entity target) {} public NavStatus Tick(World w, Entity p, float now, out float2 move) { move = default; return NavStatus.Arrived; } public void Dispose(World w) {} }
public enum SkillStatus { Running, Done, Failed, Cancelled }
public struct BodyInput { public float2 face, move; public int slot; public static BodyInput Idle => new BodyInput { slot = -1 }; }
public abstract class AISkill { public string Name, Key, Reason; public float StartTime; public SkillStatus Status = SkillStatus.Running; public List<string> Facts = new List<string>(); public abstract bool Start(World w, Entity p, float now); public abstract BodyInput Tick(World w, Entity p, float now); public virtual string Progress(World w, Entity p) => ""; public virtual void Cleanup(World w) {} protected BodyInput Finish(SkillStatus s, string why) { Status = s; Reason = why; return BodyInput.Idle; } }
public class WaitSkill : AISkill { public readonly float Seconds; public WaitSkill(float s) { Seconds = s; Key = "wait"; } public override bool Start(World w, Entity p, float now) => true; public override BodyInput Tick(World w, Entity p, float now) => BodyInput.Idle; }
public sealed class AICandidate { public string kind, key, desc, actionMode; public ObjectID itemId; public int itemCount, waitSeconds; public Entity entity; public int2 tile; public bool progress; public AISmelt.Selection smelt; }
public static class AITestSwitches { public static bool CraftScript, ShareEmpty; }   // 실행층 정비 ① 커밋 5: craftscript (off here: the smelt checks as before; the short mark is core-tests')   // 공용생활 커밋 2: share.empty (off here: the take ends as before)
