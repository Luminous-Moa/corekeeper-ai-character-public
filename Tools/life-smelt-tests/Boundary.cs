// Only Unity/ECS, game data and input boundaries (as Tools/life-cook-tests). The smelt options, checks, ledger, skill and
// reports are the linked production AISmelt.cs and Core/AISmeltRules.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
namespace Unity.Collections { public enum Allocator { Temp } }
namespace Unity.Transforms { public struct LocalTransform { public float3 Position; } }
namespace Unity.Entities {
 public struct Entity : IEquatable<Entity> {public int Index,Version;public static Entity Null=>default;public bool Equals(Entity o)=>Index==o.Index&&Version==o.Version;public override bool Equals(object o)=>o is Entity e&&Equals(e);public override int GetHashCode()=>HashCode.Combine(Index,Version);public static bool operator==(Entity a,Entity b)=>a.Equals(b);public static bool operator!=(Entity a,Entity b)=>!a.Equals(b);}
 public struct BlobAssetReference<T> {public T Value;}
 public struct ComponentType {public Type Type;public static ComponentType ReadOnly<T>()=>new ComponentType{Type=typeof(T)};}
 public sealed class DynamicBuffer<T> : List<T> {public int Length=>Count;}
 public sealed class EntityArray:List<Entity>,IDisposable {public void Dispose(){}}
 public sealed class EntityQuery:IDisposable {readonly EntityManager em;readonly ComponentType[] types;public EntityQuery(EntityManager e,ComponentType[] t){em=e;types=t;}public EntityArray ToEntityArray(Unity.Collections.Allocator a){var l=new EntityArray();l.AddRange(em.All.Where(e=>!em.Prefab.Contains(e)&&types.All(t=>em.Has(e,t.Type))));return l;}public int CalculateEntityCount()=>ToEntityArray(default).Count;public T GetSingleton<T>()=>em.GetComponentData<T>(ToEntityArray(default)[0]);public void Dispose(){}}
 public sealed class EntityManager {readonly Dictionary<(Entity,Type),object> values=new Dictionary<(Entity,Type),object>();public readonly List<Entity> All=new List<Entity>();public readonly HashSet<Entity> Prefab=new HashSet<Entity>();public Entity New(){var e=new Entity{Index=All.Count+1,Version=1};All.Add(e);return e;}public bool Has(Entity e,Type t)=>values.ContainsKey((e,t));public bool Exists(Entity e)=>All.Contains(e);public bool HasComponent<T>(Entity e)=>Has(e,typeof(T));public bool HasBuffer<T>(Entity e)=>Has(e,typeof(DynamicBuffer<T>));public T GetComponentData<T>(Entity e)=>(T)values[(e,typeof(T))];public DynamicBuffer<T> GetBuffer<T>(Entity e,bool readOnly=false)=>(DynamicBuffer<T>)values[(e,typeof(DynamicBuffer<T>))];public void Set<T>(Entity e,T v)=>values[(e,typeof(T))]=v;public DynamicBuffer<T> Buffer<T>(Entity e,params T[] v){var b=new DynamicBuffer<T>();b.AddRange(v);Set(e,b);return b;}public EntityQuery CreateEntityQuery(params ComponentType[] types)=>new EntityQuery(this,types);}
 public sealed class World { public bool IsCreated = true; public EntityManager EntityManager = new EntityManager(); }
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
public struct Disabled {}
public struct CraftingTimerSlotBuffer { public float timeLeftToCraft; }

// ---- mod boundaries (Unity side, not smelt policy)
public static class AISlot { public const int Smelt = 21; }
public sealed class AIAgent { public string Name = "test"; public static AIAgent Cur = new AIAgent(); public static readonly List<AIAgent> All = new List<AIAgent> { Cur }; readonly Dictionary<int, object> s = new Dictionary<int, object>(); public T Get<T>(int key) where T : class, new() { if (!s.ContainsKey(key)) s[key] = new T(); return (T)s[key]; } }
public struct FrameProfScope : IDisposable { public void Dispose() { } }
public static class AIFrameProf { public static FrameProfScope S(string name) => default; public static FrameProfScope D(string group, string part) => default; }
public static class AIPlayerSpikeMod { public static readonly List<string> Logs = new List<string>(); public static void Log(string s) => Logs.Add(s); public static void LogError(string s, Exception e) => Logs.Add("ERROR " + s + " " + e); public static void Reply(string s) {} }
public static class AIMemory
{
    public sealed class Data { public string[] smeltText; public long[] smeltNum; public int smeltOrderSaved; public string[] smeltOrderText; public long[] smeltOrderNum; }
    public struct Station { public ObjectID id; public int2 tile; public long seenUnix; public bool placed; }
    public static readonly List<Station> Stations = new List<Station>();
    public static List<Station> RememberedStations(float3 pos) => Stations.Where(s => !AIVision.CanSee(pos, s.tile)).ToList();
    public static void MarkDirty() {}
}
public sealed class AIObservation { public float3 pos; }
public static class AIExperience
{
    public static readonly List<string> Confirmations = new List<string>();
    public static void FacilityOk(AIGoal goal, string mode, string item, string where)
        => Confirmations.Add(mode + "|" + item + "|" + where);
}
public sealed class AIGoal { public GoalKind kind; public string mode = "", where = "", source = ""; public ObjectID item; public int count; public bool whereExplicit, byCode; public bool IsReal => kind != GoalKind.None; public string Text => $"{kind} {mode} {item} {count}"; }   // source / Text: 재실기 N7 (AISmelt.UnusedAfterStep)
public static class AIGoals { public static AIGoal Goal = new AIGoal(); public static int GoalRevision; }
public static class AIVision
{
    public static bool Visible = true;
    public static Func<int2, bool> VisibleAt;
    public static bool CanSee(float3 a, float2 b) => VisibleAt != null ? VisibleAt(new int2((int)MathF.Round(b.x), (int)MathF.Round(b.y))) : Visible;
    public static bool CanSee(float3 a, int2 b) => VisibleAt != null ? VisibleAt(b) : Visible;
}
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
public sealed class TunnelPlan { public List<int2> path = new List<int2> { default, default }; public float EstimatedSeconds = 7; public bool partial, ShutLeg, noCloser, FrontAtEdge, nearFront; public string frontWords = ""; }
public static class AIBrain
{
    internal static bool CanUseApproachPlan(TunnelPlan p)
        => p != null && AIDestApproachRules.CanUseApproachRoute(true, p.partial, p.ShutLeg, p.noCloser, p.FrontAtEdge, p.nearFront);
    internal static string ApproachRouteRejectWhy(TunnelPlan p, string fallback)
        => AIDestApproachRules.FormatRouteRejectWhy(p != null, p != null && p.noCloser, p != null && p.ShutLeg, p?.frontWords, fallback);
}
public static class AIApproach
{
    public static readonly HashSet<int2> BlockedStands = new HashSet<int2>();
    public static TunnelPlan FirstCached(World w, Entity p, IList<int2> t, out int2 st, out string why)
    {
        for (int i = 0; i < t.Count; i++)
        {
            if (BlockedStands.Contains(t[i])) continue;
            st = t[i]; why = ""; return new TunnelPlan();
        }
        st = default; why = t.Count > 0 ? "길 막힘" : "no stand"; return null;
    }
    public static AICandidate WalkCandidate(int2 tile, string label, bool progress) => new AICandidate { kind = "dig", key = $"dig:{tile.x},{tile.y}", tile = tile, progress = progress };
}
public static class AIBase
{
    public const float ChestReach = 2;
    public static int ButtonChestNotes;   // 사실 수정 2026-11-09: a confirmed put reads the nearby remembered chests again
    public static void NoteButtonChests(World server, Entity player, Entity station) { ButtonChestNotes++; }
    public sealed class ChestMem { public ObjectID id; public int2 tile; public long openedUnix; public Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>(); }
    public sealed class ChestView { public float3 pos; public Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>(); }
    public static readonly List<ChestMem> Remembered = new List<ChestMem>();
    public static List<ChestMem> OwnChests() => new List<ChestMem>(Remembered);
    public static ChestView View(World server, Entity chest, float3 me)
    {
        var em = server.EntityManager;
        if (!em.Exists(chest) || !em.HasComponent<Unity.Transforms.LocalTransform>(chest) || !em.HasBuffer<ContainedObjectsBuffer>(chest)) return null;
        var v = new ChestView { pos = em.GetComponentData<Unity.Transforms.LocalTransform>(chest).Position };
        foreach (var x in em.GetBuffer<ContainedObjectsBuffer>(chest, true))
            if (x.objectID != ObjectID.None && x.amount > 0) v.items[x.objectID] = (v.items.TryGetValue(x.objectID, out int cur) ? cur : 0) + x.amount;
        return v;
    }
}
public static class AIChestStock
{
    public static StockPart Near(int2 at, string key, AIStockScope.NearKind kind)
    {
        var chests = new List<StockChest>();
        foreach (var m in AIBase.OwnChests())
        {
            var items = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in m.items) if (kv.Value > 0) items[kv.Key.ToString()] = kv.Value;
            chests.Add(new StockChest { Key = $"chest:{m.id}@{m.tile.x},{m.tile.y}", X = m.tile.x, Y = m.tile.y, Opened = m.openedUnix != 0, Items = items });
        }
        return AIStockScope.Part(AIStockScope.NearKey(key), AIStockScope.NearLabel(kind), AIStockScope.Near(chests, at.x, at.y), false);
    }
    public static StockPart NearNow(World w, Entity p, Entity station, StockPart part)
    {
        if (part == null) return null;
        var em = w.EntityManager;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var c in AICraft.CraftChests(w, p, station))
            if (em.HasBuffer<ContainedObjectsBuffer>(c))
                foreach (var x in em.GetBuffer<ContainedObjectsBuffer>(c, true))
                    if (x.objectID != ObjectID.None && x.amount > 0) counts[x.objectID.ToString()] = (counts.TryGetValue(x.objectID.ToString(), out int cur) ? cur : 0) + x.amount;
        var merged = new StockPart { Scope = part.Scope, Label = part.Label };
        foreach (var kv in counts) merged.Items[kv.Key] = kv.Value;
        return merged;
    }
}
public static class AIPlanner
{
    public static readonly List<PlanStep> Rest = new List<PlanStep>(); public static List<PlanStep> PlanRest() => new List<PlanStep>(Rest);
    public static List<PlanStep> PlanRestWithEarly() => new List<PlanStep>(Rest);
    public static string FirstTakeStation() => "";
    // 공용생활 커밋 6–7 (검수 impl-2 9): the running plan the take split reads (none here: inPlan false) and the events it says
    public sealed class State { public AIPlanQueue Plan = new AIPlanQueue(); }
    public static State Cur = new State();
    public static readonly List<string> Events = new List<string>();
    public static long AddEventRecord(EventRecord draft, bool force = true, bool preserveGoalRev = false)
    {
        if (draft != null) Events.Add(AIReportEvents.RenderEvent(draft, 0, 0));
        return Events.Count;
    }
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
public sealed class AIWalkStep { public bool Active { get; private set; } public string FailReason = ""; public SkillEnd FailCode; public void Start(World w, Entity p, int2 tile, float reach, float now, StallPolicy stall = default) { Active = true; } public WalkStatus Step(World w, Entity p, float now, out BodyInput input, bool? arriveNow = null, bool bypassDoorWait = false, int holdSlot = -1, Func<bool> directOk = null, float2 directDir = default) { input = new BodyInput { slot = holdSlot }; return WalkStatus.Arrived; } public void Stop() { Active = false; } public WalkFailWords Words(string lead, string tail = "", string leadShape = null, string tailShape = null, string leadTarget = null, string tailTarget = null) => WalkFailWords.Of(lead, FailReason, null, null, tail, NavFail.None, null, leadShape, FailReason, null, tailShape, leadTarget ?? tailTarget); }
public enum SkillStatus { Running, Done, Failed, Cancelled }
public struct BodyInput { public float2 face, move; public int slot; public static BodyInput Idle => new BodyInput { slot = -1 }; }
public abstract class AISkill { public string Name, Key, Reason; public FailureWorkKeyFact WorkKey; public FailureReasonFact Failure; public SkillEnd End; public WalkFailWords Walk; public float StartTime; public SkillStatus Status = SkillStatus.Running; public List<string> Facts = new List<string>(); public abstract bool Start(World w, Entity p, float now); public abstract BodyInput Tick(World w, Entity p, float now); public virtual string Progress(World w, Entity p) => ""; public virtual void Cleanup(World w) {} public void SetWorkKey(string key, FailureWorkKeyFact workKey) { Key = key ?? ""; WorkKey = workKey; } public void SetFailure(FailureReasonFact fact) { Failure = fact; Reason = fact.Text ?? ""; } protected void PrepareFailure(string shape, string reasonTarget = null) { } public FailureReasonFact ResolveFailure() => Failure.HasValue ? Failure : Walk != null && Walk.Owns(Reason) ? Walk.ToFailureFact(Reason) : FailureReasonFact.Fixed(Reason); public string NoteWalk(WalkFailWords w) { Walk = w; Failure = w != null ? w.ToFailureFact(w.Reason) : default; return w.Reason; } protected BodyInput Finish(SkillStatus s, string why) { Status = s; Reason = why; return BodyInput.Idle; } protected BodyInput Finish(SkillStatus s, string why, SkillEnd end) { End = end; return Finish(s, why); } protected BodyInput Finish(SkillStatus s, FailureReasonFact fact) { SetFailure(fact); Status = s; return BodyInput.Idle; } protected BodyInput Finish(SkillStatus s, FailureReasonFact fact, SkillEnd end) { End = end; return Finish(s, fact); } protected BodyInput FinishWalkFail(AIWalkStep walk, string lead, string tail = "", string leadShape = null, string tailShape = null, string leadTarget = null, string tailTarget = null) { var w = walk.Words(lead, tail, leadShape, tailShape, leadTarget, tailTarget); NoteWalk(w); return Finish(SkillStatus.Failed, w.Reason, walk.FailCode); } }
public class WaitSkill : AISkill { public readonly float Seconds; public WaitSkill(float s) { Seconds = s; Key = "wait"; } public override bool Start(World w, Entity p, float now) => true; public override BodyInput Tick(World w, Entity p, float now) => BodyInput.Idle; }
public sealed class AICandidate { public string kind, key, actionMode; public ObjectID itemId; public int itemCount, waitSeconds; public Entity entity; public int2 tile; public bool progress; public AISmelt.Selection smelt; }
public static class AITestSwitches { public static bool ShareEmpty; }
