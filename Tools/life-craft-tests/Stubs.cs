using System.Collections;
namespace Unity.Collections { public enum Allocator {Temp} }
namespace Unity.Transforms {public struct LocalTransform {public Unity.Mathematics.float3 Position;}}
namespace Unity.Entities {
 public struct BlobAssetReference<T> where T : unmanaged { public bool IsCreated => true; }
 public struct Entity {public int Index, Version;public static Entity Null=>default;public static bool operator ==(Entity a,Entity b)=>a.Index==b.Index;public static bool operator !=(Entity a,Entity b)=>!(a==b);public override bool Equals(object o)=>o is Entity e&&e==this;public override int GetHashCode()=>Index;public override string ToString()=>Index.ToString();}
 public class World {readonly Dictionary<Type,SystemBase> systems=new();public T GetOrCreateSystemManaged<T>() where T:SystemBase,new(){if(!systems.TryGetValue(typeof(T),out var value)){value=new T{World=this};systems.Add(typeof(T),value);}return(T)value;}public bool IsCreated=true;public EntityManager EntityManager=new();}

 public abstract class SystemBase {public World World;public EntityManager EntityManager=>World.EntityManager;protected abstract void OnUpdate();public void TestUpdate()=>OnUpdate();}
 public class ComponentSystemGroup:SystemBase {public void AddSystemToUpdateList(SystemBase system){}public void SortSystems(){}protected override void OnUpdate(){}}
 public sealed class DisableAutoCreationAttribute:Attribute{}
 public sealed class UpdateInGroupAttribute:Attribute{public UpdateInGroupAttribute(Type t){}}
 [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
 public sealed class UpdateBeforeAttribute:Attribute{public UpdateBeforeAttribute(Type t){}}
 public class DynamicBuffer<T>:IEnumerable<T> {readonly List<T> values=new();public int Length=>values.Count;public T this[int i]{get=>values[i];set=>values[i]=value;}public void Add(T x)=>values.Add(x);public IEnumerator<T> GetEnumerator()=>values.GetEnumerator();IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();}
 public enum EntityQueryOptions {Default=0,IncludeDisabledEntities=2}
 public sealed class EntityQueryDesc {public object[] All;public object[] None;public EntityQueryOptions Options;}
 public class EntityManager {
 public void CompleteAllTrackedJobs(){}
 public void CompleteDependencyBeforeRO<T>(){}
 readonly Dictionary<int,int> versions=new();readonly Dictionary<(int,Type),object> data=new();readonly HashSet<int> deleted=new();
 public bool Exists(Entity e)=>e.Index>0&&!deleted.Contains(e.Index);
 public void Remove(Entity e)=>deleted.Add(e.Index);
 public bool HasBuffer<T>(Entity e)=>data.ContainsKey((e.Index,typeof(DynamicBuffer<T>)));
 public bool HasComponent<T>(Entity e)=>data.ContainsKey((e.Index,typeof(T)));
 public DynamicBuffer<T> GetBuffer<T>(Entity e,bool readOnly=false)=>(DynamicBuffer<T>)data[(e.Index,typeof(DynamicBuffer<T>))];
 public T GetComponentData<T>(Entity e)=>(T)data[(e.Index,typeof(T))];
 public void Put<T>(Entity e,T x){versions[e.Index]=e.Version;data[(e.Index,typeof(T))]=x;}
 public void PutBuffer<T>(Entity e,DynamicBuffer<T> b){versions[e.Index]=e.Version;data[(e.Index,typeof(DynamicBuffer<T>))]=b;}
 public Query CreateEntityQuery(EntityQueryDesc desc)=>new(this,(desc?.All??Array.Empty<object>()).Cast<Type>().ToArray());
 public Query CreateEntityQuery(params object[] x)=>new(this,x.Cast<Type>().ToArray());
 public Entity[] Find(Type[] types)=>data.Keys.Select(k=>k.Item1).Distinct().Where(i=>!deleted.Contains(i)&&types.All(t=>data.ContainsKey((i,t))||data.ContainsKey((i,typeof(DynamicBuffer<>).MakeGenericType(t))))).Select(i=>new Entity{Index=i,Version=versions.GetValueOrDefault(i)}).ToArray();
 }
 public static class ComponentType {public static object ReadOnly<T>()=>typeof(T);public static object ReadWrite<T>()=>typeof(T);}
 public sealed class TempEntities:IEnumerable<Entity>,IDisposable {readonly Entity[] items;public TempEntities(Entity[] x){items=x;}public IEnumerator<Entity> GetEnumerator()=>((IEnumerable<Entity>)items).GetEnumerator();IEnumerator IEnumerable.GetEnumerator()=>items.GetEnumerator();public void Dispose(){}}
 public class Query:IDisposable {readonly EntityManager em;readonly Type[] types;public Query(EntityManager e,Type[] t){em=e;types=t;}public int CalculateEntityCount()=>em.Find(types).Length;public T GetSingleton<T>()=>em.GetComponentData<T>(em.Find(types)[0]);public Entity GetSingletonEntity()=>em.Find(types)[0];public TempEntities ToEntityArray(Unity.Collections.Allocator a)=>new(em.Find(types));public void Dispose(){}}
}
public static class AIReadQuery<T> {public static Unity.Entities.Query Of(Unity.Entities.World w)=>w.EntityManager.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<T>());}
public enum ObjectID {None,Wood,WallDirtBlock,CopperOre,TinOre,TinMiningPick,IronMiningPick,ScarletMiningPick,OctarineMiningPick,GalaxiteMiningPick,SolariteMiningPick,WoodenWorkBench,WoodSword,WoodMiningPick,CopperMiningPick,CopperBar,Furnace,Torch,SalvageAndRepairStation,CopperBreastArmor,CopperHelm,CopperSword,MiningPick,Chest,Ring,Pouch,Bag,UpgradeForge,Leash,LarvaBossStatue,SlimeBossStatue,LarvaHiveBossStatue,NatureBossStatue,LarvaBossCrystal,SlimeBossCrystal,HiveBossCrystal,RitualDagger,BirdBossScanner}
public enum ObjectType {Helm,BreastArmor,PantsArmor,Necklace,Ring,Offhand,Bag,Lantern,Pouch,MiningPick,MeleeWeapon,NonUsable,Pet,Eatable,CastingItem,Instrument}
public enum Rarity {Common,Legendary}
public class ObjectInfo {public ObjectWithAmount[] requiredObjectsToCraft;public Unity.Mathematics.int2 prefabTileSize,prefabCornerOffset;public bool centerIsAtEntityPosition;public bool isStackable;public ObjectType objectType;public Rarity rarity;}
public struct ObjectDataCD {public ObjectID objectID;public int amount,variation,variationUpdateCount;}
public struct ContainedObjectsBuffer {public ObjectDataCD objectData;public int auxDataIndex;public ObjectID objectID=>objectData.objectID;public int variation=>objectData.variation;public int amount=>objectData.amount;public int variationUpdateCount=>objectData.variationUpdateCount;public bool EqualsExact(ContainedObjectsBuffer x)=>objectID==x.objectID&&variation==x.variation&&amount==x.amount&&variationUpdateCount==x.variationUpdateCount&&auxDataIndex==x.auxDataIndex;}
public struct InventoryBuffer {public int startIndex,size,sizeX,sizeY,extraInventorySizeSlot,maxSize,extraSize;public ulong extraInventoryCategoryTagsMask;public bool cantAddObjectsToInventory,canOnlyContainOneItemPerSlot,objectsGetLockedInPlace;}
public struct InventoryAutoTransferEnabledCD {}
public struct LockedObjectsBuffer {public bool Value;}
public struct InventorySlotRequirementBuffer {public int inventoryIndex,slotIndex;public bool requirementAppliesToAllSlots,denyLegendaryRarity;public ulong acceptsObjectsWithTags;public ObjectID[] acceptsObjectIds;}
public struct EquipmentCD {public int helmSlotIndex,breastSlotIndex,pantsSlotIndex,necklaceSlotIndex,ring1SlotIndex,ring2SlotIndex,offHandIndex,bagIndex,lanternIndex,pouch1Index;public int GetPouchSlotIndex(int i)=>pouch1Index+i;}
public struct EquipmentPresetsBuffer {public EquipmentCD equipment;}
public struct ActiveEquipmentPresetCD {public int Value;}
public struct PetOwnerCD {public int SlotIndex;}public struct UpgradeSlotCD {public int slotIndex;}public struct ScannerCD {public bool summonInsteadOfScan;}
public struct VanitySlotsCD {public int helmVanitySlotIndex,breastVanitySlotIndex,pantsVanitySlotIndex;}
public struct UIActionBuffer {public Unity.NetCode.NetworkTick tick;public UIInputActionData actionData;}
public struct UIActionsCD {public Unity.NetCode.NetworkTick lastActionTick;}
public struct HealthCD {public int health;}
public struct WorldInfoCD {public bool guestMode;}
public struct BossStatueCD {public ObjectID acceptsCrystalID;public bool doneLoadingUp;public bool hasCrystal;}
public struct CattleCD {}
public struct PlayerGhost {public int adminPrivileges;}
public enum CraftingType {Manual,ProcessResources,Cattle,BossStatue,BiomeBossStatue,BiomeBossHydraStatue} public struct CraftingCD {public int outputSlotIndex;public CraftingType craftingType;public static bool IsProcessAutoCrafter(CraftingType t)=>t==CraftingType.ProcessResources;}
public struct ObjectCategoryTagsCD {public ulong tagsBitMask;}
public struct OverrideLegendaryForSlotRequirementsCD {}
public struct ExtraInventoryCD {public int size;public ulong categoryTagsMask;}
public struct LevelEntitiesBuffer {public Unity.Entities.Entity entity;}
public struct LevelCD {public int level;}
public struct EquippedObjectCD {public int equippedSlotIndex;public ContainedObjectsBuffer containedObject;}
public enum PickUpItemState {BlockPickupUntilReEnterStart,IsBeingPickedUp,ForcePickUp,HasBeenPickedUp}
public struct PickUpItemSystem {}
public struct PickUpItemCD {public Unity.Entities.Entity targetEntity;public PickUpItemState state;}
public static class LevelScaling {public static int GetMaxLevel()=>20;}
public static class PugDatabase {public struct PugDatabaseBank {} public struct CraftingSettings {public ObjectCategoryTag canOnlyUseAnyMaterialsWithTag;}public struct EntityObjectInfo {public bool isStackable;public int initialAmount;public CraftingSettings CraftingSettings;public FakeArray<ObjectWithAmount> requiredObjectsToCraft;}public static EntityObjectInfo[] Data=new EntityObjectInfo[128];public static ref EntityObjectInfo GetEntityObjectInfo(ObjectID id,object bank)=>ref Data[(int)id];public static ref FakeArray<ObjectWithAmount> GetRequiredObjectsToCraft(ObjectID id,object bank)=>ref Data[(int)id].requiredObjectsToCraft;
 public struct DatabaseBankCD {public Unity.Entities.BlobAssetReference<PugDatabaseBank> databaseBankBlob;}
 public static ObjectInfo GetObjectInfo(ObjectID id,int v=0)=>id==ObjectID.None?null:new(){requiredObjectsToCraft=(int)id<Data.Length&&Data[(int)id].requiredObjectsToCraft.Values!=null?Data[(int)id].requiredObjectsToCraft.Values:(id==ObjectID.Torch?new[]{new ObjectWithAmount{objectID=ObjectID.Wood,amount=1}}:null),isStackable=id==ObjectID.Wood||id==ObjectID.Torch,objectType=id==ObjectID.CopperBreastArmor?ObjectType.BreastArmor:id==ObjectID.CopperSword?ObjectType.MeleeWeapon:id==ObjectID.MiningPick?ObjectType.MiningPick:id==ObjectID.Wood?ObjectType.NonUsable:id==ObjectID.Ring?ObjectType.Ring:id==ObjectID.Pouch?ObjectType.Pouch:id==ObjectID.Bag?ObjectType.Bag:ObjectType.Helm};
 public static Unity.Entities.Entity GetPrimaryPrefabEntity(ObjectID id,object blob,int variation)=>new(){Index=1000+(int)id};
}
public static class PlayerController {public static bool ItemIsBroken(ObjectDataCD d)=>d.amount==0;}
public class AIGoal {public string Text=>kind.ToString();public GoalKind kind=GoalKind.None;public bool IsReal=>kind!=GoalKind.None;public bool byCode;public ObjectID item;public string source="host";public int slot=-1,keep=-1,count,startCount;public int[] slots;public bool all;public string where="",itemName="",mode="",second="",from="",gearSet="",countIs="";public GoalRefFact Ref=>new GoalRefFact(kind,item.ToString(),item!=ObjectID.None,itemName,count,-1,-1,keep,slot,slots,all,where,mode,second,false,from);}
// 목표 수 규칙 (13969afd): StepProgress as the mod counts it, with the main inventory of AICraft.MainCount as the bag (the fixture has no gear, broken or cursor slots)
public static class AIGoals {public static int GoalRevision;public static AIGoal Goal=new AIGoal();public static bool StepProgress(Unity.Entities.World w,Unity.Entities.Entity p,out AIGoalCount.HaveResult have,out long acquired,out int bag,out long progress){have=null;acquired=0;bag=0;progress=0;if(Goal==null||(Goal.kind!=GoalKind.Gather&&Goal.kind!=GoalKind.Craft))return false;bag=AICraft.MainCount(w,p,Goal.item);have=new AIGoalCount.HaveResult{Total=bag,Bag=bag};acquired=Math.Max(0,bag-Goal.startCount);progress=AIGoalCount.Progress(Goal.countIs,have.Total,acquired);return true;}}
public class AIAgent {public string Id=Guid.NewGuid().ToString();public object[] Slots=new object[1];public T Get<T>(int slot) {if(Slots[slot]==null)Slots[slot]=Activator.CreateInstance(typeof(T),true);return(T)Slots[slot];}public string Name="fixture";public static AIAgent Cur=new();public static AIAgent Find(string token)=>null;}
public class AIObservation {public static AIObservation Take(Unity.Entities.World w,Unity.Entities.Entity p,bool d)=>new(){pos=AIBody.Pos(w,p)};public Unity.Mathematics.float3 pos;}
public class AICandidate {public string craftWalk="";public AICraftSelection craft;public Unity.Entities.Entity entity;public string targetLabel;public WalkTargetKind walkTarget;public string kind,actionMode,key;public LifeSelection life;public AIInventoryMove inventory;public string value;public ObjectID itemId;public int itemVariation,itemCount;public bool progress;}
public static class AIBody {public static string HostName()=>"";public static ObjectID FindWeapon(Unity.Entities.World w,Unity.Entities.Entity p)=>ObjectID.CopperSword;public static ObjectID FindWeapon(Unity.Entities.World w,Unity.Entities.Entity p,out bool broken){broken=false;return FindWeapon(w,p);}public static Dictionary<ObjectID,int> InventoryCounts(Unity.Entities.World w,Unity.Entities.Entity p)=>new();public static int MainEnd(Unity.Entities.EntityManager em,Unity.Entities.Entity p,int len)=>Math.Min(40,len);public static Unity.Mathematics.float3 Pos(Unity.Entities.World w,Unity.Entities.Entity p)=>w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(p).Position;public static Unity.Mathematics.int2 TileOf(Unity.Mathematics.float3 p)=>new((int)p.x,(int)p.z);}

namespace Inventory {
 public class InventorySystemGroup:Unity.Entities.ComponentSystemGroup {}
 public struct InventoryUpdateSystem {}
 public class InventoryChangeData {public string mode;public Unity.Entities.Entity fromEntity,toEntity;public int from,to,count;public Unity.Mathematics.float3 pos;}
 public static class Create {public static InventoryChangeData Sort(Unity.Entities.Entity a,bool player)=>new(){mode="sort",fromEntity=a};public static InventoryChangeData QuickStack(Unity.Entities.Entity a,Unity.Entities.Entity b)=>new(){mode="quickstack",fromEntity=a,toEntity=b};public static InventoryChangeData QuickStackToNearbyChests(Unity.Entities.Entity a)=>new(){mode="quickstack_nearby",fromEntity=a};public static CraftActionData Craft(ObjectID item,int amount,int free,Unity.Entities.Entity p,Unity.Entities.Entity station)=>new(){objectId=item,amount=amount,craftingEntity=station};public static InventoryChangeData MoveOrDropItem(Unity.Entities.Entity a,int source,Unity.Entities.Entity b,int dest,int output,Unity.Mathematics.float3 pos)=>new(){mode="stow",fromEntity=a,toEntity=b,from=source,to=dest};
 public static InventoryChangeData Swap(Unity.Entities.Entity a,Unity.Entities.Entity b,int x,int y)=>new(){mode="swap",fromEntity=a,toEntity=b,from=x,to=y};
 public static InventoryChangeData MoveAmount(Unity.Entities.Entity a,int x,Unity.Entities.Entity b,int y,int end,int count,bool destroy)=>new(){mode="move",fromEntity=a,toEntity=b,from=x,to=y,count=count};
 public static InventoryChangeData DropItem(Unity.Entities.Entity a,int x,int count,Unity.Mathematics.float3 pos,Unity.Entities.Entity blocked)=>new(){mode="drop",fromEntity=a,from=x,count=count,pos=pos};
 }}
public static class AIVision {public static Func<Unity.Mathematics.float3,Unity.Mathematics.float2,bool> CanSeeFn;public static bool CanSee(Unity.Mathematics.float3 p,Unity.Mathematics.int2 t)=>CanSee(p,(Unity.Mathematics.float2)t);public static bool CanSee(Unity.Mathematics.float3 p,Unity.Mathematics.float2 t)=>CanSeeFn==null||CanSeeFn(p,t);public static AIViewRect ViewRect(Unity.Mathematics.float3 p)=>AIViewRect.Of(p.xz,new Unity.Mathematics.float2(15f,8.5f));}
public static partial class AIMemory {public struct Station {public ObjectID id;public Unity.Mathematics.int2 tile;public long seenUnix;public bool placed;}public static string Ago(long x)=>"last seen";public static List<Station> Remembered=new();public static List<Station> RememberedStations(Unity.Mathematics.float3 p)=>Remembered;public static bool SeenTile(Unity.Mathematics.int2 p)=>true;}
public class SeenPlayer {public Unity.Entities.Entity entity;public string name;public bool isAi;public int health=100,maxHealth=100;public Unity.Mathematics.float3 pos;}
public static partial class AITeammates {
    public static List<SeenPlayer> Seen = new();
    public static List<SeenPlayer> Visible(Unity.Entities.World w, Unity.Entities.Entity p) => Seen;
    public static bool IsHostToken(string where) => string.IsNullOrWhiteSpace(where) || string.Equals(where.Trim(), "host", StringComparison.OrdinalIgnoreCase) || where.Trim() == "호스트";
    public static string NormalizeTargetWhere(string where) => IsHostToken(where) ? "" : where.Trim();
    public static bool IsSelf(Unity.Entities.Entity player, string where) => false;
    public static bool IsTargetAlive(Unity.Entities.World server, Unity.Entities.Entity target) => true;
    public static bool MatchesSeenPlayer(string where, SeenPlayer p) => p != null && (IsHostToken(where) ? !p.isAi : string.Equals(p.name ?? "", where.Trim(), StringComparison.OrdinalIgnoreCase));
    public static bool Target(Unity.Entities.World server, Unity.Entities.Entity player, string where, out Unity.Entities.Entity target, out Unity.Mathematics.float3 pos, out string name, out bool isAi, out bool live, out float seenAt)
    {
        var sp = Seen.Find(p => MatchesSeenPlayer(where, p));
        if (sp != null) { target = sp.entity; pos = sp.pos; name = sp.name ?? ""; isAi = sp.isAi; live = true; seenAt = UnityEngine.Time.realtimeSinceStartup; return true; }
        target = Unity.Entities.Entity.Null; pos = default; name = ""; isAi = false; live = false; seenAt = -1f; return false;
    }
}
public static partial class AIApproach {
    internal static Route FirstCached(Unity.Entities.World w, Unity.Entities.Entity p, IList<Unity.Mathematics.int2> targets,
        out Unity.Mathematics.int2 stand, out string why, AITunnel.MaterialPlans materialPlans, bool walkOnly = false)
        => FirstCached(w, p, targets as List<Unity.Mathematics.int2> ?? new List<Unity.Mathematics.int2>(targets), out stand, out why, walkOnly);
    public class Route {public List<Unity.Mathematics.int2> path=new(),walls=new();public Dictionary<Unity.Mathematics.int2,int> breaks=new();public float EstimatedSeconds;public bool partial,ShutLeg,noCloser,FrontAtEdge,nearFront;public string frontWords="";public string WallSummary()=>"fixture";public string BlockSummary()=>"fixture";public bool Open=>walls.Count==0;}public static Route FirstCached(Unity.Entities.World w,Unity.Entities.Entity p,List<Unity.Mathematics.int2> targets,out Unity.Mathematics.int2 stand,out string why,bool walkOnly=false){if(targets==null||targets.Count==0||(Blocked!=null&&Blocked(targets))||(walkOnly&&WalkOnlyBlocked!=null&&WalkOnlyBlocked(targets))){stand=default;why="fixture: no route";return null;}stand=targets[0];why=null;return new();}public static Route FirstCachedWithUnseen(Unity.Entities.World w,Unity.Entities.Entity p,IList<Unity.Mathematics.int2> targets,out Unity.Mathematics.int2 stand,out string why,out bool unseenBlocked){unseenBlocked=false;return FirstCached(w,p,targets as List<Unity.Mathematics.int2>??new List<Unity.Mathematics.int2>(targets),out stand,out why);}public static Func<List<Unity.Mathematics.int2>,bool> Blocked;public static Func<List<Unity.Mathematics.int2>,bool> WalkOnlyBlocked;public static AICandidate WalkCandidate(Unity.Mathematics.int2 t,string label,bool progress,WalkTargetKind walkTarget=WalkTargetKind.None)=>new(){kind="walk",key="walk:"+t.x+","+t.y,targetLabel=label,walkTarget=walkTarget,progress=progress};}
public static partial class AIBase {public static bool TestBlockedBaseStand;public static bool ArrivedAtBase(Unity.Entities.World w,Unity.Entities.Entity p,out float dist){var pos=AIBody.Pos(w,p);dist=Unity.Mathematics.math.distance(pos.xz,TestBlockedBaseStand?new Unity.Mathematics.float2(3,0):new Unity.Mathematics.float2(0,0));return dist<=0.5f;}public static bool AtBase(Unity.Mathematics.float3 p)=>Unity.Mathematics.math.distance(p.xz,new Unity.Mathematics.float2(0,0))<=0.5f;public static List<AICandidate> Candidates(Unity.Entities.World w,Unity.Entities.Entity p,AIObservation o,string key,AIGoal goal=null)=>new List<AICandidate>{new AICandidate{kind="dig",key="fixture:base"}};public static Dictionary<ObjectID,int> Missing=new();public static void ResetMissing()=>Missing.Clear();public static void NoteMissing(ObjectID item,int need,string forWhat=null)=>Missing[item]=need;public static ObjectID ChestTarget(Unity.Entities.World w,Unity.Entities.Entity p)=>ObjectID.None;public static Unity.Mathematics.int2 BaseTile=>default;public static void NoteButtonChests(Unity.Entities.World w,Unity.Entities.Entity p,Unity.Entities.Entity s){}
 public const float ChestReach=2,BaseRadius=10;public static readonly List<ChestMem> Memories=new();
 public class ChestMem {public ObjectID id;public Unity.Mathematics.int2 tile;public bool placed;public bool fromTable,tableLive,tableStale;public int slots,free;public long openedUnix;public Dictionary<ObjectID,int> items=new();}
 public class ChestView {public Unity.Entities.Entity entity;public ObjectID id;public Unity.Mathematics.float3 pos;public float dist;}
 public static List<ChestMem> OwnChests()=>new(Memories);
 public static float BaseDistTile(Unity.Mathematics.int2 t)=>Unity.Mathematics.math.distance(default,t);
 internal static bool InWorldBase(Unity.Mathematics.int2 t)=>false;
 public static ChestMem Own(ChestView v)=>Memories.Find(m=>m.id==v.id&&Unity.Mathematics.math.all(m.tile==AIBody.TileOf(v.pos)));
 public static string ChestText(ChestMem m,Unity.Mathematics.float3 p)=>"known own chest";
 public static string ChestShape(ChestMem m)=>"known own chest";
 public static string ContentsWhen(ChestMem c)=>"기억 시점";
 public static bool StorableKind(Unity.Entities.World w,ObjectID id,int variation)=>id==ObjectID.Wood;
 public static bool BareStoreTakes(Unity.Entities.World w,ObjectID id,int variation)=>StorableKind(w,id,variation);
 public static List<ChestView> ChestsInView(Unity.Entities.World w,Unity.Entities.Entity p) {var result=new List<ChestView>();using var q=w.EntityManager.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<InventoryAutoTransferEnabledCD>(),Unity.Entities.ComponentType.ReadOnly<Unity.Transforms.LocalTransform>());using var es=q.ToEntityArray(Unity.Collections.Allocator.Temp);foreach(var e in es){var pos=w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(e).Position;result.Add(new(){entity=e,pos=pos,id=w.EntityManager.GetComponentData<ObjectDataCD>(e).objectID,dist=Unity.Mathematics.math.distance(AIBody.Pos(w,p).xz,pos.xz)});}return result;}
 public static ChestMem NoteOpened(Unity.Entities.World w,Unity.Entities.Entity chest)=>Own(new(){entity=chest,pos=w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(chest).Position,id=w.EntityManager.GetComponentData<ObjectDataCD>(chest).objectID});
}





namespace Pug.Properties {}
namespace PugTilemap {}
namespace Pug.UnityExtensions {}
namespace Unity.Physics {}
namespace UnityEngine {public static class Time {public static float realtimeSinceStartup;public static int frameCount;}}
namespace Unity.NetCode {public struct NetworkTick {public uint Value;public static NetworkTick Invalid=>default;public bool IsValid=>Value!=0;public bool IsNewerThan(NetworkTick old)=>unchecked((int)(Value-old.Value))>0;public void Add(uint amount){Value+=amount;}public static bool operator ==(NetworkTick a,NetworkTick b)=>a.Value==b.Value;public static bool operator !=(NetworkTick a,NetworkTick b)=>!(a==b);public override bool Equals(object x)=>x is NetworkTick t&&t==this;public override int GetHashCode()=>Value.GetHashCode();}public struct NetworkTime {public NetworkTick ServerTick;}}
public enum ObjectCategoryTag {None,Any}
public enum ConditionID {ReducedAnvilEquipmentCosts}
public struct AnvilCD {}
public struct SummarizedConditionsBuffer {}
public static class EntityUtility {public static int GetConditionValue(ConditionID id,Unity.Entities.Entity entity,Unity.Entities.World world)=>0;}
public struct ObjectWithAmount {public ObjectID objectID;public int amount;}
public struct FakeArray<T> {public T[] Values;public int Length=>Values?.Length??0;public T this[int i]=>Values[i];}
public struct CanCraftObjectsBuffer {public ObjectID objectID;public int amount,entityAmountToConsume;public bool allowCraftingNone;public float craftingTimeOverride;}
public struct CraftBuffer {public Unity.Entities.Entity playerEntity;public Inventory.CraftActionData craftActionData;}
public enum UIInputAction {Craft,InventoryChange}
public struct UIInputActionData {public UIInputAction action;public Inventory.InventoryChangeData inventoryChangeData;public Inventory.CraftActionData craftActionData;}
public struct EnemyCD {}
public struct TileCD {}
public static class AIPlayerSpikeMod {public static readonly List<string> Logs=new();public static void Log(string s){Logs.Add(s);}public static void LogError(string s,Exception e){}public static void Reply(string s){}internal static AIAgent AiAgentOf(Unity.Entities.Entity e)=>null;}
public class AITileReader {public AITileReader(Unity.Entities.World w){}public IEnumerable<TopData> Layers(Unity.Mathematics.int2 p)=>Array.Empty<TopData>();public bool Walkable(Unity.Mathematics.int2 p)=>Walls==null||!Walls(p);/* 가방상자 실기4 결함 6: fixture walls */public static Func<Unity.Mathematics.int2,bool> Walls;public bool HasWall(Unity.Mathematics.int2 p,out TileCD wall,out bool hasOre,out int oreTileset){wall=default;hasOre=false;oreTileset=-1;return Walls!=null&&Walls(p);}public TopData Top(Unity.Mathematics.int2 p)=>new();public struct TopData {public object tileType;public int tileset;}}
namespace Inventory {public struct CraftActionData {public ObjectID objectId;public int amount;public Unity.Entities.Entity craftingEntity;}}
public static class AISlot {public const int LifeTree=0;}
namespace UnityEngine.Networking {}
public static partial class AIBrain {
 private sealed partial class State {public Dictionary<ObjectID,ObjectID> _prepForNow=new();}
 private static State S=new();private static string _blockNote="";
 public static AIGoal Goal=>AIGoals.Goal;internal static bool CraftScriptGive(AIGoal g)=>false;/* 실행층 정비 ① 커밋 3 */
 public static void ObserveExecution(string result,AISkill skill=null,bool notifyUpper=false,bool lowerOnly=false,bool isLifeResult=false,string obsKey=null){}   // the full AILife.Ended boundary (life receipt only)
 public static List<AICandidate> TestPrep(Unity.Entities.World world,Unity.Entities.Entity player,out List<ObjectID> wanted){wanted=WantedItems(world,player,out var candidates);return candidates;}
 public static void TestWalksAfterTakes(List<AICandidate> l)=>WalksAfterTakes(l);
 internal static bool CanUseApproachPlan(AIApproach.Route p)=>p!=null&&AIDestApproachRules.CanUseApproachRoute(true,p.partial,p.ShutLeg,p.noCloser,p.FrontAtEdge,p.nearFront);
 internal static string ApproachRouteRejectWhy(AIApproach.Route p,string fallback)=>AIDestApproachRules.FormatRouteRejectWhy(p!=null,p!=null&&p.noCloser,p!=null&&p.ShutLeg,p?.frontWords,fallback);
}
public static class AICook {public static List<(ObjectID id,string why)> ToolTargets(Unity.Entities.World w,Unity.Entities.Entity p)=>new();}
public static class AITunnel {public sealed class MaterialPlans { } public static Dictionary<ObjectID,int> ToolBonus=new();/* production: the remembered bonus, else a mining weapon's game data (none in the fake DB) */public static bool KnownBonus(Unity.Entities.World w,ObjectID id,int variation,out int bonus,out string note){note="";return ToolBonus.TryGetValue(id,out bonus);} internal static ToolShortSealInfo CheckToolShortSeal(Unity.Entities.World w,Unity.Entities.Entity p,IList<Unity.Mathematics.int2> stands)=>default;}
public static class AIPlaceSpot {public static void AddUnique(List<AICandidate> target,List<AICandidate> source)=>target.AddRange(source);}
public static class AIBasePlanPlace {public static List<AICandidate> Options(Unity.Entities.World w,Unity.Entities.Entity p,ObjectID item,string head,string why,bool progress,bool toBlocks,out string none,Unity.Mathematics.int2? at=null,string onlyId=null,float reachR=0f){none=null;return null;}}
// Maintenance request/receipt policy is covered by core-tests MaintenanceRulesTests; these unrelated-feature boundaries keep craft regression focused.
public sealed class MaintenanceRequest {}
public static class AIMaintenance {
 public static readonly GearSlotHistoryRing History = new();
 public static long Unix = 2000;
 public static readonly List<AIInventoryMove> NotedMoves = new();
 public static readonly List<(int slotA, ContainedObjectsBuffer beforeA, int slotB, ContainedObjectsBuffer beforeB)> NotedSwaps = new();
 public static void Reset(){ History.Clear(); Unix = 2000; NotedMoves.Clear(); NotedSwaps.Clear(); }
 public static string SlotBarrier(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static string StaleMove(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static void MovePosted(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m,Unity.NetCode.NetworkTick tick,Inventory.InventoryChangeData data){}
 public static string MoveReceiptReady(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static string MoveObservationReady(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static void MoveObserved(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m,int amount){}
 public static void RecordUnusedTaken(Unity.Entities.World w,Unity.Entities.Entity p,int slot,ContainedObjectsBuffer item,int salvageGoalRev=0){}
 public static void NoteInventoryMove(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m){
  if (m == null) return;
  NotedMoves.Add(m);
  bool durFrom = m.beforeFrom.objectID != ObjectID.None && AIGearState.MaxDurability(m.beforeFrom) > 0;
  bool durTo = m.beforeTo.objectID != ObjectID.None && AIGearState.MaxDurability(m.beforeTo) > 0;
  AIGearSlotHistory.RecordInventoryMove(History, m.ToSlotInfo(p, durFrom, durTo), Unix);
 }
 public static void NoteSwap(int slotA,ContainedObjectsBuffer beforeA,int slotB,ContainedObjectsBuffer beforeB){
  NotedSwaps.Add((slotA, beforeA, slotB, beforeB));
  string idA = beforeA.objectID == ObjectID.None ? "" : beforeA.objectID.ToString();
  string idB = beforeB.objectID == ObjectID.None ? "" : beforeB.objectID.ToString();
  bool durA = beforeA.objectID != ObjectID.None && AIGearState.MaxDurability(beforeA) > 0;
  bool durB = beforeB.objectID != ObjectID.None && AIGearState.MaxDurability(beforeB) > 0;
  AIGearSlotHistory.RecordSwap(History, slotA, idA, beforeA.variation, durA, beforeA.amount, slotB, idB, beforeB.variation, durB, beforeB.amount, Unix);
 }
}

namespace Unity.NetCode {public class PredictedSimulationSystemGroup:Unity.Entities.ComponentSystemGroup {}}
// 2026-11-08 장비 상태: the wear words of a durability item (production AIGearState reads DurabilityCD from the game DB); the
// fake DB has none, so every slot shows its count only, as before
public static partial class AIGearState {public static string SlotState(ContainedObjectsBuffer x)=>null;public static string SlotStateShape(ContainedObjectsBuffer x)=>null;public static StockBagSlotFact BagSlot(int slot, ContainedObjectsBuffer x, int count)=>new StockBagSlotFact{Slot=slot,Item=x.objectID.ToString(),Variation=x.variation,Amount=x.amount,Count=count};public static StockWornSlotFact WornSlot(string name, int slot, ContainedObjectsBuffer x, int count)=>new StockWornSlotFact{Name=name,Slot=slot,Item=x.objectID.ToString(),Variation=x.variation,Amount=x.amount,Count=count};}
// 2026-11-08 자동 가공 boundary for the real AIBrain.Prep (life-smelt-tests runs the real AISmelt): which results only a
// furnace-like station makes, and a marker note
public static class AISmelt
{
    public static readonly HashSet<ObjectID> SmeltOnly = new HashSet<ObjectID>();
    public static bool IsSmeltOnly(Unity.Entities.World w, Unity.Entities.Entity p, ObjectID id) => SmeltOnly.Contains(id);
    public static bool PutShortage(Unity.Entities.World w, Unity.Entities.Entity p, out ObjectID m, out int n) { m = ObjectID.None; n = 0; return false; }
    public static CraftPrepEntry PrepEntry(Unity.Entities.World w, Unity.Entities.Entity p, ObjectID item, int n, string why) => CraftPrepEntry.SmeltOnly(item.ToString(), n, why, new CraftPrepSmeltFact(false, "", false, new[] { "Furnace" }, false, "", 0, 0f, 0, 0, "", null));
    public static string PrepNote(Unity.Entities.World w, Unity.Entities.Entity p, ObjectID item, int n, string why) => AIReportObs.RenderCraftPrepEntry(PrepEntry(w, p, item, n, why));
    public static List<ObjectID> StationKindsFor(Unity.Entities.World w, ObjectID item) => new List<ObjectID>();
    public static SmeltRecipe Recipe(Unity.Entities.World w, ObjectID station, ObjectID item) => null;
    // 검수 작은 것 10 boundary: what the real AISmelt.PrepMaterial counts (bag + chests near the known station; life-smelt-tests run it)
    public static (ObjectID mat, int per, int have)? Material;
    public static bool PrepMaterial(Unity.Entities.World w, Unity.Entities.Entity p, ObjectID item, out ObjectID mat, out int per, out int have)
    { mat = Material?.mat ?? ObjectID.None; per = Material?.per ?? 1; have = Material?.have ?? 0; return Material != null; }
}

// Known-way plan and TunnelSkill stub.
public sealed class TunnelPlan {public List<Unity.Mathematics.int2> path=new();public List<(Unity.Mathematics.int2 p,ObjectID obj,int hits)> walls=new();public Dictionary<Unity.Mathematics.int2,int> breaks=new();public bool partial,ShutLeg,noCloser,FrontAtEdge,nearFront;public string frontWords="";public bool Open=>walls.Count==0;public float EstimatedSeconds=>path.Count*0.3f;public string BlockSummary()=>walls.Count+"개";}
public sealed class TunnelSkill : AISkill
{
    public static int Started;
    public static int FastStarted;
    public static int PlanStarted;
    public bool FillPending;
    internal bool FailedUnseen;
    public bool IsFastWalk { get; }
    public override bool HoldsDoor => false;
    public TunnelSkill(Unity.Mathematics.int2 t, bool wall, bool open, string what) { Name = "굴 파며 가기"; }
    private TunnelSkill(Unity.Mathematics.int2 t, string what) { Name = "걷기"; IsFastWalk = true; }
    public static TunnelSkill FastWalk(Unity.Mathematics.int2 target, string what, float tolerance = 0.45f, bool allowBlockedTarget = false, bool withNavTail = true) => new TunnelSkill(target, what);
    public override bool Start(Unity.Entities.World w, Unity.Entities.Entity p, float n) { Started++; if (IsFastWalk) FastStarted++; else PlanStarted++; return true; }
    internal BodyInput TickFast(Unity.Entities.World w, Unity.Entities.Entity p, float n, bool arriveNow) { Status = SkillStatus.Done; return BodyInput.Idle; }
    public override BodyInput Tick(Unity.Entities.World w, Unity.Entities.Entity p, float n) { Status = SkillStatus.Done; return BodyInput.Idle; }
    public override string Progress(Unity.Entities.World w, Unity.Entities.Entity p) => "fixture";
}

// a member with no gear set
public static class AIGearSets {internal static string NameOf(int preset)=>"";internal static bool HasSet(int preset)=>false;internal static bool HasSets=>false;internal static int PresetOf(string name)=>string.IsNullOrEmpty(name)?-1:-2;internal static string CheckName(Unity.Entities.World w,Unity.Entities.Entity p,string name)=>"세팅이 아직 없음";internal static void Picked(Unity.Entities.World w,Unity.Entities.Entity p,AIGoal g){}internal static string PickDone(Unity.Entities.World w,Unity.Entities.Entity p,string name)=>null;internal static string CheckPick(Unity.Entities.World w,Unity.Entities.Entity p,string name)=>"세팅이 아직 없음";internal static void NoteHand(Unity.Entities.World w,Unity.Entities.Entity p,AIGoal g){}}
public static class AIPlanner {
    public static class Cur { public static readonly AIPlanQueue Plan = new(); }
    public static bool PlanOwns(string source) => Cur.Plan.Owns(source);
    internal static GearFacts UnusedMatch(Unity.Entities.World server, Unity.Entities.Entity player, Unity.Entities.Entity chest = default) => null;
    public static bool Salvaging;/* a give run first (AIPlanner.SalvagingGoal): only then the give limits hold */internal static bool SalvagingGoal(AIGoal g)=>Salvaging&&g!=null;internal static void OnCoopItemDelivered(string fromId,string toId,string itemId,int count,float now){}internal static void OnGiveInterceptedByOther(string fromId,string takerId,string intendedName,string itemId,int count,float now){}}
// AIWayLayer boundary (the failure memory's plan read): this fixture's route stub is a whole way, no plan is no way (AIWayMemory.PlanSays on its facts)
public static class AIWayLayer {internal static class Memory {internal static WayPlanSays PlanResult(Unity.Mathematics.int2 t,AIApproach.Route p,string key,ref string why)=>AIWayMemory.PlanSays(p!=null,false,false,false);internal static void NoteChestToolSeal(Unity.Mathematics.int2 t,int need,int tested,(int x,int y)[] tiles,string why){}} internal static class Facts {internal static string ErrandRouteWords(Unity.Entities.World w,Unity.Entities.Entity p,Unity.Mathematics.int2 t,AIApproach.Route plan)=>$"아는 길 {plan.path.Count}칸";}}
// AIChestWay boundary (the way record of a chest): ErrandRoute writes PlanFound; this fixture's route stub is AIApproach.Route (a whole way)
public static class AIChestWay {public static readonly List<Unity.Mathematics.int2> FoundAt=new();public static readonly List<Unity.Mathematics.int2> PlanFoundAt=new();internal static void Found(Unity.Mathematics.int2 t)=>FoundAt.Add(t);internal static void PlanFound(Unity.Mathematics.int2 t)=>PlanFoundAt.Add(t);public static bool Reaches(AIApproach.Route p)=>p!=null;public static ChestWay Of(Unity.Mathematics.int2 t)=>default;}
public sealed class AIWalkStep
{
    public bool Active { get; private set; }
    public bool HoldsDoor;
    public string FailReason = "blocked";
    public SkillEnd FailCode;
    public void Start(Unity.Entities.World w, Unity.Entities.Entity p, Unity.Mathematics.int2 t, float r, float n, StallPolicy stall = default) { Active = true; }
    public void Retarget(Unity.Entities.World w, Unity.Mathematics.int2 t, float n) { }
    public WalkStatus Step(Unity.Entities.World w, Unity.Entities.Entity p, float n, out BodyInput input, bool? arriveNow = null, bool bypassDoorWait = false, int holdSlot = -1, Func<bool> directOk = null, Unity.Mathematics.float2 directDir = default) { input = new BodyInput { slot = holdSlot }; return WalkStatus.Arrived; }
    public void Stop() { Active = false; }
    public WalkFailWords Words(string lead, string tail = "", string leadShape = null, string tailShape = null, string leadTarget = null, string tailTarget = null)
        => WalkFailWords.Of(lead, FailReason, null, null, tail, NavFail.None, null, leadShape, FailReason, null, tailShape, leadTarget ?? tailTarget);
}
public static class AIChestStock
{
    public static StockPart Near(Unity.Mathematics.int2 at, string key, AIStockScope.NearKind kind)
    {
        var stock = AIBase.KnownChests().ConvertAll(c => new StockChest {
            Key = $"chest:{c.id}@{c.tile.x},{c.tile.y}", X = c.tile.x, Y = c.tile.y,
            Opened = c.openedUnix != 0, Items = c.items.ToDictionary(x => x.Key.ToString(), x => x.Value)
        });
        return AIStockScope.Part(AIStockScope.NearKey(key), AIStockScope.NearLabel(kind), AIStockScope.Near(stock, at.x, at.y), false);
    }
}
public sealed class FacilityPickupSuppressPreSystem {}
