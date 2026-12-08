using System.Collections;
namespace Unity.Collections { public enum Allocator {Temp} }
namespace Unity.Mathematics {
 public struct float2 {public float x,y;public float2(float a,float b){x=a;y=b;}public static implicit operator float2(int2 v)=>new(v.x,v.y);}
 public struct float3 {public float x,y,z;public float3(float a,float b,float c){x=a;y=b;z=c;}public float2 xz=>new(x,z);}
 public struct int2 {public int x,y;public int2(int a,int b){x=a;y=b;}public static bool operator ==(int2 a,int2 b)=>a.x==b.x&&a.y==b.y;public static bool operator !=(int2 a,int2 b)=>!(a==b);public override bool Equals(object x)=>x is int2 y&&this==y;public override int GetHashCode()=>HashCode.Combine(x,y);}
 public static class math {public static int min(int a,int b)=>Math.Min(a,b);public static float min(float a,float b)=>Math.Min(a,b);public static int max(int a,int b)=>Math.Max(a,b);public static float max(float a,float b)=>Math.Max(a,b);public static bool all(bool a)=>a;public static float distance(float2 a,float2 b)=>MathF.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y));}
}
namespace Unity.Transforms {public struct LocalTransform {public Unity.Mathematics.float3 Position;}}
namespace Unity.Entities {
 public struct Entity {public int Index, Version;public static Entity Null=>default;public static bool operator ==(Entity a,Entity b)=>a.Index==b.Index;public static bool operator !=(Entity a,Entity b)=>!(a==b);public override bool Equals(object o)=>o is Entity e&&e==this;public override int GetHashCode()=>Index;public override string ToString()=>Index.ToString();}
 public class World {public bool IsCreated=true;public EntityManager EntityManager=new();readonly Dictionary<Type,SystemBase> systems=new();public T GetOrCreateSystemManaged<T>() where T:SystemBase,new(){if(!systems.TryGetValue(typeof(T),out var value)){value=new T{World=this};systems.Add(typeof(T),value);}return(T)value;}}
 public abstract class SystemBase {public World World;public EntityManager EntityManager=>World.EntityManager;protected abstract void OnUpdate();public void TestUpdate()=>OnUpdate();}
 public class ComponentSystemGroup:SystemBase {public void AddSystemToUpdateList(SystemBase system){}public void SortSystems(){}protected override void OnUpdate(){}}
 public sealed class DisableAutoCreationAttribute:Attribute{}
 public sealed class UpdateInGroupAttribute:Attribute{public UpdateInGroupAttribute(Type t){}}
 public sealed class UpdateBeforeAttribute:Attribute{public UpdateBeforeAttribute(Type t){}}
 public class DynamicBuffer<T>:IEnumerable<T> {readonly List<T> values=new();public int Length=>values.Count;public T this[int i]{get=>values[i];set=>values[i]=value;}public void Add(T x)=>values.Add(x);public IEnumerator<T> GetEnumerator()=>values.GetEnumerator();IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();}
 public class EntityManager {
 readonly Dictionary<(int,Type),object> data=new();readonly HashSet<int> deleted=new();
 public void CompleteAllTrackedJobs(){}
 public bool Exists(Entity e)=>e.Index>0&&!deleted.Contains(e.Index);
 public void Remove(Entity e)=>deleted.Add(e.Index);
 public bool HasBuffer<T>(Entity e)=>data.ContainsKey((e.Index,typeof(DynamicBuffer<T>)));
 public bool HasComponent<T>(Entity e)=>data.ContainsKey((e.Index,typeof(T)));
 public DynamicBuffer<T> GetBuffer<T>(Entity e,bool readOnly=false)=>(DynamicBuffer<T>)data[(e.Index,typeof(DynamicBuffer<T>))];
 public T GetComponentData<T>(Entity e)=>(T)data[(e.Index,typeof(T))];
 public void Put<T>(Entity e,T x)=>data[(e.Index,typeof(T))]=x;
 public void PutBuffer<T>(Entity e,DynamicBuffer<T> b)=>data[(e.Index,typeof(DynamicBuffer<T>))]=b;
 public Query CreateEntityQuery(params object[] x)=>new(this,x.Cast<Type>().ToArray());
 public Entity[] Find(Type[] types)=>data.Keys.Select(k=>k.Item1).Distinct().Where(i=>!deleted.Contains(i)&&types.All(t=>data.ContainsKey((i,t))||data.ContainsKey((i,typeof(DynamicBuffer<>).MakeGenericType(t))))).Select(i=>new Entity{Index=i}).ToArray();
 }
 public static class ComponentType {public static object ReadOnly<T>()=>typeof(T);}
 public sealed class TempEntities:IEnumerable<Entity>,IDisposable {readonly Entity[] items;public TempEntities(Entity[] x){items=x;}public IEnumerator<Entity> GetEnumerator()=>((IEnumerable<Entity>)items).GetEnumerator();IEnumerator IEnumerable.GetEnumerator()=>items.GetEnumerator();public void Dispose(){}}
 public class Query:IDisposable {readonly EntityManager em;readonly Type[] types;public Query(EntityManager e,Type[] t){em=e;types=t;}public int CalculateEntityCount()=>em.Find(types).Length;public T GetSingleton<T>()=>em.GetComponentData<T>(em.Find(types)[0]);public TempEntities ToEntityArray(Unity.Collections.Allocator a)=>new(em.Find(types));public void Dispose(){}}
}
public enum ObjectID {None,Wood,CopperOre,Mushroom,Guitar,UnknownThing,PetDog,CopperBreastArmor,CopperHelm,CopperSword,MiningPick,Chest,Ring,Pouch,Bag,UpgradeForge,Bow,SummonTome,BeamStaff,Bomb,Drill,Sledge,CopperPantsArmor,SmallLantern,WoodenShield,Necklace,Leash,LaserDrillTool,IronSword}
public enum ObjectType {Helm,BreastArmor,PantsArmor,Necklace,Ring,Offhand,Bag,Lantern,Pouch,MiningPick,MeleeWeapon,NonUsable,RangeWeapon,SummoningWeapon,BeamWeapon,ThrowingWeapon,DrillTool,Sledge,Pet,Eatable,CastingItem,Instrument}
public enum Rarity {Common,Legendary}
public class ObjectInfo {public bool isStackable;public ObjectType objectType;public Rarity rarity;}
public struct ObjectDataCD {public ObjectID objectID;public int amount,variation,variationUpdateCount;}
public struct ContainedObjectsBuffer {public ObjectDataCD objectData;public int auxDataIndex;public ObjectID objectID=>objectData.objectID;public int variation=>objectData.variation;public int amount=>objectData.amount;public int variationUpdateCount=>objectData.variationUpdateCount;public bool EqualsExact(ContainedObjectsBuffer x)=>objectID==x.objectID&&variation==x.variation&&amount==x.amount&&variationUpdateCount==x.variationUpdateCount&&auxDataIndex==x.auxDataIndex;}
public struct InventoryBuffer {public int startIndex,size,sizeX,sizeY,extraInventorySizeSlot,maxSize,extraSize;public ulong extraInventoryCategoryTagsMask;public bool cantAddObjectsToInventory,canOnlyContainOneItemPerSlot,objectsGetLockedInPlace;}
public struct InventoryAutoTransferEnabledCD {}
public struct InventorySlotRequirementBuffer {public int inventoryIndex,slotIndex;public bool requirementAppliesToAllSlots,denyLegendaryRarity;public ulong acceptsObjectsWithTags;public ObjectID[] acceptsObjectIds;}
public struct EquipmentCD {public int helmSlotIndex,breastSlotIndex,pantsSlotIndex,necklaceSlotIndex,ring1SlotIndex,ring2SlotIndex,offHandIndex,bagIndex,lanternIndex,pouch1Index,pouchStride;public int GetPouchSlotIndex(int i)=>pouch1Index+i*(pouchStride==0?1:pouchStride);}
public struct EquipmentPresetsBuffer {public EquipmentCD equipment;}
public struct ActiveEquipmentPresetCD {public int Value;}
public struct PetOwnerCD {public int SlotIndex;}public struct UpgradeSlotCD {public int slotIndex;}public struct ScannerCD {public bool summonInsteadOfScan;}
public struct VanitySlotsCD {public int helmVanitySlotIndex,breastVanitySlotIndex,pantsVanitySlotIndex;}
public struct UIActionBuffer {}
public struct HealthCD {public int health;}
public struct WorldInfoCD {public bool guestMode;}
public struct PlayerGhost {public int adminPrivileges;}
public struct CraftingCD {public int outputSlotIndex;}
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
public static class PugDatabase {
 public struct DatabaseBankCD {public object databaseBankBlob;}
 public static ObjectInfo GetObjectInfo(ObjectID id)=>GetObjectInfo(id,0);
 public static ObjectInfo GetObjectInfo(ObjectID id,int v)=>id==ObjectID.None||id==ObjectID.UnknownThing?null:new(){isStackable=id==ObjectID.Wood||id==ObjectID.CopperOre||id==ObjectID.Mushroom,objectType=id==ObjectID.PetDog?ObjectType.Pet:id==ObjectID.Mushroom?ObjectType.Eatable:id==ObjectID.Guitar?ObjectType.Instrument:id==ObjectID.Bow?ObjectType.RangeWeapon:id==ObjectID.SummonTome?ObjectType.SummoningWeapon:id==ObjectID.BeamStaff?ObjectType.BeamWeapon:id==ObjectID.Bomb?ObjectType.ThrowingWeapon:id==ObjectID.Drill?ObjectType.DrillTool:id==ObjectID.Sledge?ObjectType.Sledge:id==ObjectID.CopperBreastArmor?ObjectType.BreastArmor:id==ObjectID.CopperSword||id==ObjectID.IronSword?ObjectType.MeleeWeapon:id==ObjectID.LaserDrillTool?ObjectType.BeamWeapon:id==ObjectID.MiningPick?ObjectType.MiningPick:id==ObjectID.Wood||id==ObjectID.CopperOre?ObjectType.NonUsable:id==ObjectID.Ring?ObjectType.Ring:id==ObjectID.Pouch?ObjectType.Pouch:id==ObjectID.Bag?ObjectType.Bag:id==ObjectID.CopperPantsArmor?ObjectType.PantsArmor:id==ObjectID.SmallLantern?ObjectType.Lantern:id==ObjectID.WoodenShield?ObjectType.Offhand:id==ObjectID.Necklace?ObjectType.Necklace:ObjectType.Helm};
 public static Unity.Entities.Entity GetPrimaryPrefabEntity(ObjectID id,object blob,int variation)=>new(){Index=1000+(int)id};
}
public static class PlayerController {public static bool ItemIsBroken(ObjectDataCD d)=>d.amount==0;}
public enum GoalKind {Equip,Unequip,Hold,Store,Take,Drop,Give,None,Home,Free,Farm,Cook,Craft,Other,Maintenance,Place}
public class AIGoal {public string Text=>kind.ToString();public GoalKind kind;public ObjectID item;public int slot=-1,keep=-1,count;public string where="",itemName="",mode="",second="",source="";}
public static class AIGoals {public static int GoalRevision;public static AIGoal Goal;}
public class AIAgent {public string Id=Guid.NewGuid().ToString();public object[] Slots=new object[1];public T Get<T>(int slot) {if(Slots[slot]==null)Slots[slot]=Activator.CreateInstance(typeof(T),true);return(T)Slots[slot];}public static AIAgent Cur=new();}
public class AIObservation {public Unity.Mathematics.float3 pos;public static AIObservation Take(Unity.Entities.World w,Unity.Entities.Entity p,bool all)=>new(){pos=AIBody.Pos(w,p)};}
public class AICandidate {public string kind,actionMode,key,desc;public LifeSelection life;public AIInventoryMove inventory;public ObjectID itemId;public int itemVariation,itemCount;public bool progress;}
public static class AIBody {public static string HostName()=>"";public static ObjectID SlotItem(Unity.Entities.World w,Unity.Entities.Entity p,int slot,out bool broken){broken=false;if(!AIInventory.Read(w,p,slot,out var x))return ObjectID.None;broken=PlayerController.ItemIsBroken(x.objectData);return x.objectID;}public static Dictionary<ObjectID,int> InventoryCounts(Unity.Entities.World w,Unity.Entities.Entity p)=>new();public static int MainEnd(Unity.Entities.EntityManager em,Unity.Entities.Entity p,int len)=>Math.Min(40,len);public static Unity.Mathematics.float3 Pos(Unity.Entities.World w,Unity.Entities.Entity p)=>w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(p).Position;public static Unity.Mathematics.int2 TileOf(Unity.Mathematics.float3 p)=>new((int)p.x,(int)p.z);}
public enum SkillStatus {Running,Failed,Done}
public struct BodyInput {public int slot;public bool primary,secondary;public int presetAsk;public Unity.Mathematics.float2 move;public static BodyInput Idle=>new(){slot=-1};}
public abstract class AISkill {public string Name,Key,Reason;public int Run;public float StartTime;public SkillStatus Status;public List<string> Facts=new();public abstract bool Start(Unity.Entities.World w,Unity.Entities.Entity p,float now);public abstract BodyInput Tick(Unity.Entities.World w,Unity.Entities.Entity p,float now);public abstract string Progress(Unity.Entities.World w,Unity.Entities.Entity p);public virtual void Cleanup(Unity.Entities.World w){}protected void ObserveOnce(string key,string reason){if(!Facts.Contains(reason))Facts.Add(reason);}protected BodyInput Finish(SkillStatus s,string reason){Status=s;Reason=reason;return BodyInput.Idle;}}
public static class AICraft {public static bool ParseItem(string text,out ObjectID item)=>Enum.TryParse((text??"").Split('#')[0],true,out item)&&item!=ObjectID.None;public static readonly List<Inventory.Change> Requests=new();public static bool QueueInventoryChange(Unity.Entities.World w,Unity.Entities.Entity p,Inventory.Change x){Requests.Add(x);return true;}public static bool QueueInventoryChange(Unity.Entities.World w,Unity.Entities.Entity p,Inventory.Change x,out Unity.NetCode.NetworkTick posted,out string why){posted=default;why="boundary";Requests.Add(x);return true;}public static List<Unity.Mathematics.int2> StandTilesFor(Unity.Entities.World w,Unity.Entities.Entity p,AIMemory.Station station)=>TestNoStands?new():new(){station.tile};
 /* 가방상자 실기4 결함 6: a chest closed in by walls — no walkable stand, the wall tiles round it */public static bool TestNoStands;public static List<Unity.Mathematics.int2> TestWallStands;public static List<Unity.Mathematics.int2> WallTilesFor(Unity.Entities.World w,Unity.Entities.Entity p,AIMemory.Station station)=>TestWallStands??new();}
namespace Inventory {
 public class InventorySystemGroup:Unity.Entities.ComponentSystemGroup {}
 public struct InventoryUpdateSystem {}
 public sealed class Change {public string mode;public Unity.Entities.Entity fromEntity,toEntity;public int from,to,count;public Unity.Mathematics.float3 pos;}
 public static class Create {
 public static Change Swap(Unity.Entities.Entity a,Unity.Entities.Entity b,int x,int y)=>new(){mode="swap",fromEntity=a,toEntity=b,from=x,to=y};
 public static Change MoveAmount(Unity.Entities.Entity a,int x,Unity.Entities.Entity b,int y,int end,int count,bool destroy)=>new(){mode="move",fromEntity=a,toEntity=b,from=x,to=y,count=count};
 public static Change Sort(Unity.Entities.Entity a,bool player)=>new(){mode="sort",fromEntity=a};
 public static Change QuickStack(Unity.Entities.Entity a,Unity.Entities.Entity b)=>new(){mode="quickstack",fromEntity=a,toEntity=b};
 public static Change QuickStackToNearbyChests(Unity.Entities.Entity a)=>new(){mode="quickstack_nearby",fromEntity=a};
 public static Change DropItem(Unity.Entities.Entity a,int x,int count,Unity.Mathematics.float3 pos,Unity.Entities.Entity blocked)=>new(){mode="drop",fromEntity=a,from=x,count=count,pos=pos};
 }}
public class AINavigator {public string FailReason="blocked";public static int Started;public static NavStatus TestState=NavStatus.Arrived;public void Start(Unity.Entities.World w,Unity.Entities.Entity p,Unity.Mathematics.int2 t,float r,float n,Unity.Entities.Entity e=default){Started++;}public NavStatus Tick(Unity.Entities.World w,Unity.Entities.Entity p,float n,out Unity.Mathematics.float2 move){move=default;return TestState;}public void Dispose(Unity.Entities.World w){}}
public enum NavStatus {Running,Failed,Arrived}
public static class AIVision {public static bool CanSee(Unity.Mathematics.float3 p,Unity.Mathematics.float2 t)=>true;}
public static class AIMemory {public class Station {public ObjectID id;public Unity.Mathematics.int2 tile;}}
public class SeenPlayer {public Unity.Entities.Entity entity;public string name;public bool isAi;public int health=100,maxHealth=100;public Unity.Mathematics.float3 pos;}
public static class AITeammates {public static List<SeenPlayer> Seen=new();public static List<SeenPlayer> Visible(Unity.Entities.World w,Unity.Entities.Entity p)=>Seen;}
public static class AIApproach {public static TunnelPlan FirstCached(Unity.Entities.World w,Unity.Entities.Entity p,List<Unity.Mathematics.int2> targets,out Unity.Mathematics.int2 stand,out string why){Calls++;if(TestPlanMs>0){var t=System.Diagnostics.Stopwatch.StartNew();while(t.Elapsed.TotalMilliseconds<TestPlanMs){}}if(targets.Count==0){stand=default;why="설 수 있는 아는 칸이 없음";return null;}/* the production FirstOfThree with no stand */stand=targets[0];why=null;if(TestNoRoute)return null;var plan=new TunnelPlan{path=new List<Unity.Mathematics.int2>{stand,stand,stand}};for(int i=0;i<TestWalls;i++)plan.walls.Add((stand,ObjectID.None,1));return plan;}public static bool TestNoRoute;public static int TestWalls;/* 검수 2 N-F6: plans asked, and a cold plan cost to stand in for AIBrain.PlanC */public static int Calls;public static double TestPlanMs;public static AICandidate WalkCandidate(Unity.Mathematics.int2 t,string label,bool progress,string desc)=>new(){kind="dig",key="dig:"+t.x+","+t.y,desc=desc,progress=progress}   /* production AIApproach.WalkCandidate kind/key */;}
public static class AIBase {public static bool TestBlockedBaseStand;public static bool ArrivedAtBase(Unity.Entities.World w,Unity.Entities.Entity p,out float dist){var pos=AIBody.Pos(w,p);dist=Unity.Mathematics.math.distance(pos.xz,TestBlockedBaseStand?new Unity.Mathematics.float2(3,0):new Unity.Mathematics.float2(0,0));return dist<=0.5f;}public static bool AtBase(Unity.Mathematics.float3 p)=>Unity.Mathematics.math.distance(p.xz,new Unity.Mathematics.float2(0,0))<=0.5f;public static List<AICandidate> Candidates(Unity.Entities.World w,Unity.Entities.Entity p,AIObservation o,string key,AIGoal goal=null)=>new List<AICandidate>{new AICandidate{kind="dig",key="fixture:base",desc="기지 기준점으로 이동"}};public static Unity.Mathematics.int2 BaseTile=>default;
 public const float ChestReach=2,BaseRadius=10;public static readonly List<ChestMem> Memories=new();
 public class ChestMem {public ObjectID id;public Unity.Mathematics.int2 tile;public bool placed;public int slots,free;public long openedUnix;public Dictionary<ObjectID,int> items=new();}
 // 상자 트리 재설계 (2026-11-10): the production needs record and memory words (AIBase.NoteNeed / SealNeeds / NeedFor, ContentsWhen, ItemsText, ChestText)
 public sealed class Need {public readonly List<ObjectID> ids=new();public int count;public string why="";}
 static readonly List<Need> needs=new();static List<Need> shown=new();
 public static void NoteNeed(IEnumerable<ObjectID> ids,int count,string why,string key=""){var n=new Need{count=count,why=why??""};foreach(var id in ids)if(id!=ObjectID.None&&!n.ids.Contains(id))n.ids.Add(id);needs.RemoveAll(x=>x.why==n.why);if(n.ids.Count>0)needs.Add(n);}public static void BeginNeeds()=>needs.Clear();
 public static void SealNeeds(){shown=new List<Need>(needs);needs.Clear();}
 public static List<Need> ShownNeeds=>shown;
 public static Need NeedFor(ObjectID id)=>shown.Find(x=>x.ids.Contains(id));
 public static void ClearNeeds(){needs.Clear();shown=new();}
 public static string ContentsWhen(ChestMem c){long s=Math.Max(0,DateTimeOffset.UtcNow.ToUnixTimeSeconds()-c.openedUnix);return (s<60?"방금 전":s/60+"분 전")+"에 열었을 때";}
 public static string ItemsText(Dictionary<ObjectID,int> d,int max=8){var parts=new List<string>();foreach(var kv in d)parts.Add(kv.Key+" "+kv.Value);return parts.Count==0?"비어 있음":string.Join(", ",parts);}
 public class ChestView {public Unity.Entities.Entity entity;public ObjectID id;public Unity.Mathematics.float3 pos;public float dist;}
 public static List<ChestMem> OwnChests()=>new(Memories);
 public static float BaseDistTile(Unity.Mathematics.int2 t)=>Unity.Mathematics.math.distance(default,t);
 public static ChestMem Own(ChestView v)=>Memories.Find(m=>m.id==v.id&&m.tile==AIBody.TileOf(v.pos));
 public static string ChestText(ChestMem m,Unity.Mathematics.float3 p)=>m.openedUnix==0?$"{m.id} ({m.tile.x},{m.tile.y}): 안을 아직 못 봄":$"{m.id} ({m.tile.x},{m.tile.y}): {ContentsWhen(m)} 빈 칸 {m.free}/{m.slots}, 든 것 {ItemsText(m.items)}";
 public static bool StorableKind(Unity.Entities.World w,ObjectID id,int variation)=>id==ObjectID.Wood;
 /* 제작쪽 실기결함 5: AIInventoryMenu.ScriptChestErrand reads the bag's storable items — the verbatim slice of AIBase.Storable (ExtractBase.ps1) */ public static List<(int slot, ObjectID id, int amount)> Storable(Unity.Entities.World w,Unity.Entities.Entity p,ObjectID filter)=>ReviewBase.Storable(w,p,filter);
 public static bool TestOutOfView;/* production: AIVision.CanSee */ public static List<ChestView> ChestsInView(Unity.Entities.World w,Unity.Entities.Entity p) {var result=new List<ChestView>();if(TestOutOfView)return result;using var q=w.EntityManager.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<InventoryAutoTransferEnabledCD>(),Unity.Entities.ComponentType.ReadOnly<Unity.Transforms.LocalTransform>());using var es=q.ToEntityArray(Unity.Collections.Allocator.Temp);foreach(var e in es){var pos=w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(e).Position;result.Add(new(){entity=e,pos=pos,id=w.EntityManager.GetComponentData<ObjectDataCD>(e).objectID,dist=Unity.Mathematics.math.distance(AIBody.Pos(w,p).xz,pos.xz)});}return result;}
 public static ChestMem NoteOpened(Unity.Entities.World w,Unity.Entities.Entity chest){var m=Own(new(){entity=chest,pos=w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(chest).Position,id=w.EntityManager.GetComponentData<ObjectDataCD>(chest).objectID});if(m==null)return null;
  /* as production: opening reads the actual contents into the memory */ var b=w.EntityManager.GetBuffer<ContainedObjectsBuffer>(chest);var items=new Dictionary<ObjectID,int>();int free=0;for(int i=0;i<b.Length;i++){if(b[i].objectID==ObjectID.None){free++;continue;}items.TryGetValue(b[i].objectID,out int n);items[b[i].objectID]=n+AIInventory.Quantity(b[i]);}m.items=items;m.free=free;m.slots=b.Length;m.openedUnix=DateTimeOffset.UtcNow.ToUnixTimeSeconds();return m;}
}






public static class AISlot {public const int LifeTree=0;}
namespace Unity.NetCode {public class PredictedSimulationSystemGroup:Unity.Entities.ComponentSystemGroup {}public struct NetworkTick {public uint Value;}}
public sealed class MaintenanceRequest {}
public static class AIMaintenance {
 public static readonly List<AIInventoryMove> NotedMoves = new();
 public static void Reset(){ NotedMoves.Clear(); }
 public static string SlotBarrier(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static string StaleMove(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static void MovePosted(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m,Unity.NetCode.NetworkTick tick,Inventory.Change data){}
 public static string MoveReceiptReady(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static string MoveObservationReady(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static void MoveObserved(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m,int amount){}
 public static void NoteInventoryMove(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m){ if (m != null) NotedMoves.Add(m); }
 public static void NoteSwap(int slotA,ContainedObjectsBuffer beforeA,int slotB,ContainedObjectsBuffer beforeB){}
}
// 2026-11-08 장비 상태: the wear words of a durability item (production AIGearState reads DurabilityCD from the game DB); the
// fake DB has none, so every slot shows its count only, as before
public static class AIGearState {public static string SlotState(ContainedObjectsBuffer x)=>null;public static string SlotFacts(ContainedObjectsBuffer x)=>null;public static int MaxDurability(ContainedObjectsBuffer x)=>0;}
// 사용자 플레이 3 D: the give slot order (production Core/AIGearWear.GiveOrder; with the switch off here it is never asked)
// 사용자 플레이 3 E: a hold / equip already met (production Core/AICraftScript.cs HandStepDone; with the switch off here it is never asked)
public struct HandItem {public int Slot;public string Name,Item;public int Amount,Max;public bool Wanted;public HandItem(int slot,string item,int amount,int max,string name="",bool wanted=true){Slot=slot;Item=item;Amount=amount;Max=max;Name=name;Wanted=wanted;}}
public static class HandStepDone {public static string Met(bool hold,string item,string where,int stepSlot,HandItem held,IEnumerable<HandItem> worn,IEnumerable<HandItem> bag)=>null;}
public static class AIGearWear {public static List<int> GiveOrder(IList<(int slot,int amount,int max)> s){var l=new List<int>();foreach(var x in s)l.Add(x.slot);return l;}public static List<int> DropOrder(IList<(int slot,int amount,int max)> s)=>GiveOrder(s);}

// 검수 1 F2 adapters: the known-way plan and the walk that breaks walls on it (the production TunnelSkill)
public sealed class TunnelPlan {public List<Unity.Mathematics.int2> path=new();public List<(Unity.Mathematics.int2 p,ObjectID obj,int hits)> walls=new();public Dictionary<Unity.Mathematics.int2,int> breaks=new();public float EstimatedSeconds=>path.Count*0.3f;public string BlockSummary()=>walls.Count+"개";}
public sealed class TunnelSkill : AISkill {public static int Started;public static Unity.Mathematics.int2 LastTarget;public static bool LastWall;public bool FillPending;public TunnelSkill(Unity.Mathematics.int2 t,bool wall,bool open,string what){Name="굴 파며 가기";LastTarget=t;LastWall=wall;}public static bool TestStartAtStand;/* 검수 2 N-B1: production Start is false with Status Done when the stand is already reached */public override bool Start(Unity.Entities.World w,Unity.Entities.Entity p,float n){Started++;if(TestStartAtStand){Status=SkillStatus.Done;Reason="목표 도착";return false;}return true;}public override BodyInput Tick(Unity.Entities.World w,Unity.Entities.Entity p,float n){Status=SkillStatus.Done;return BodyInput.Idle;}public override string Progress(Unity.Entities.World w,Unity.Entities.Entity p)=>"fixture";}

// 실행층 정비 ① (2026-11-11, 검수 1 2026-11-12): the give skill reads its switch and asks the planner whether the give runs first (production AIDecisions / AIPlanner); off here: the skill as before
public static class AITestSwitches {public static bool CraftScript;}
public static class AIExperience {public static void Ate(Unity.Entities.World server,Unity.Entities.Entity player,ObjectID id,int variation,int n=1){}}   // 먹은음식-기억(1ddfaee4) InventorySkill의 가방 먹기 기록: 시험에선 아무것도 안 함
public static class AIPlanner {public static bool Salvaging;/* a give run first (AIPlanner.SalvagingGoal): only then the give limits hold */internal static bool SalvagingGoal(AIGoal g)=>Salvaging&&g!=null;}
// 공용생활 커밋 6–7 (검수 impl-2 9): the 공용 ledger hooks AIInventory calls (store / take / give notes, the chest take cap) — alone in the world:
// nothing held by another, so a take is never cut; the notes are recorded only
public static class AIShare {public static readonly List<string> Notes=new();public static int ChestTakeAllowed(string item,int cx,int cy,int inChest,int want,out string why){why=null;return want;}public static void NoteStored(Unity.Entities.World w,Unity.Entities.Entity chest,ObjectID item,int n)=>Notes.Add($"stored {item} {n}");public static void NoteTaken(Unity.Entities.World w,Unity.Entities.Entity chest,ObjectID item,int n)=>Notes.Add($"taken {item} {n}");public static void NoteGaveAway(Unity.Entities.World w,Unity.Entities.Entity player,ObjectID item,int n,string receiver)=>Notes.Add($"gave {item} {n} {receiver}");public static long NowUnixMs=>0;public static bool TakeCutSince(string item,long sinceMs,out string where,out int othersHeld){where=null;othersHeld=0;return false;}}
// 공용생활 실기 1판 D2 (2c9de5b2): AIInventory.GoalDone reads the take-cut words; no share cut is ever seen here (TakeCutSince false)
public static class AIShareRules {public static bool TakeShortDone(int moved,int count,bool cutInStep)=>cutInStep&&moved>0&&(count<=0||moved<count);public static string TakeShortText(int moved,int count,string item,string where,int othersHeld)=>$"take short {moved}/{count} {item} {where} {othersHeld}";}
