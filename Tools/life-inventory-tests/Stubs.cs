using System.Collections;
namespace Unity.Collections { public enum Allocator {Temp} }
namespace Unity.Transforms {public struct LocalTransform {public Unity.Mathematics.float3 Position;}}
namespace UnityEngine {public static class Time {public static float realtimeSinceStartup;}}
namespace Unity.Entities {
 public struct Entity {public int Index, Version;public static Entity Null=>default;public static bool operator ==(Entity a,Entity b)=>a.Index==b.Index;public static bool operator !=(Entity a,Entity b)=>!(a==b);public override bool Equals(object o)=>o is Entity e&&e==this;public override int GetHashCode()=>Index;public override string ToString()=>Index.ToString();}
 public class World {public bool IsCreated=true;public EntityManager EntityManager=new();readonly Dictionary<Type,SystemBase> systems=new();public T GetOrCreateSystemManaged<T>() where T:SystemBase,new(){if(!systems.TryGetValue(typeof(T),out var value)){value=new T{World=this};systems.Add(typeof(T),value);}return(T)value;}}
 public abstract class SystemBase {public World World;public EntityManager EntityManager=>World.EntityManager;protected abstract void OnUpdate();public void TestUpdate()=>OnUpdate();}
 public class ComponentSystemGroup:SystemBase {public void AddSystemToUpdateList(SystemBase system){}public void SortSystems(){}protected override void OnUpdate(){}}
 public sealed class DisableAutoCreationAttribute:Attribute{}
 public sealed class UpdateInGroupAttribute:Attribute{public UpdateInGroupAttribute(Type t){}}
 [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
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
public static class AIReadQuery<T> {public static Unity.Entities.Query Of(Unity.Entities.World w)=>w.EntityManager.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<T>());}
public enum ObjectID {None,Wood,CopperOre,Mushroom,Guitar,UnknownThing,PetDog,CopperBreastArmor,CopperHelm,CopperSword,MiningPick,Chest,Ring,Pouch,Bag,UpgradeForge,Bow,SummonTome,BeamStaff,Bomb,Drill,Sledge,CopperPantsArmor,SmallLantern,WoodenShield,Necklace,Leash,LaserDrillTool,IronSword,Hoe}
public enum ObjectType {Helm,BreastArmor,PantsArmor,Necklace,Ring,Offhand,Bag,Lantern,Pouch,MiningPick,MeleeWeapon,NonUsable,RangeWeapon,SummoningWeapon,BeamWeapon,ThrowingWeapon,DrillTool,Sledge,Pet,Eatable,CastingItem,Instrument,Hoe}
public enum Rarity {Common,Legendary}
public class ObjectInfo {public bool isStackable;public ObjectType objectType;public Rarity rarity;}
public struct ObjectDataCD {public ObjectID objectID;public int amount,variation,variationUpdateCount;}
public struct ContainedObjectsBuffer {public ObjectDataCD objectData;public int auxDataIndex;public ObjectID objectID=>objectData.objectID;public int variation=>objectData.variation;public int amount=>objectData.amount;public int variationUpdateCount=>objectData.variationUpdateCount;public bool EqualsExact(ContainedObjectsBuffer x)=>objectID==x.objectID&&variation==x.variation&&amount==x.amount&&variationUpdateCount==x.variationUpdateCount&&auxDataIndex==x.auxDataIndex;}
public struct InventoryBuffer {public int startIndex,size,sizeX,sizeY,extraInventorySizeSlot,maxSize,extraSize;public ulong extraInventoryCategoryTagsMask;public bool cantAddObjectsToInventory,canOnlyContainOneItemPerSlot,objectsGetLockedInPlace;}
public struct InventoryAutoTransferEnabledCD {}
public struct LockedObjectsBuffer {public bool Value;}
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
 public static ObjectInfo GetObjectInfo(ObjectID id,int v)=>id==ObjectID.None||id==ObjectID.UnknownThing?null:new(){isStackable=id==ObjectID.Wood||id==ObjectID.CopperOre||id==ObjectID.Mushroom,objectType=id==ObjectID.PetDog?ObjectType.Pet:id==ObjectID.Mushroom?ObjectType.Eatable:id==ObjectID.Guitar?ObjectType.Instrument:id==ObjectID.Leash?ObjectType.CastingItem:id==ObjectID.Bow?ObjectType.RangeWeapon:id==ObjectID.SummonTome?ObjectType.SummoningWeapon:id==ObjectID.BeamStaff?ObjectType.BeamWeapon:id==ObjectID.Bomb?ObjectType.ThrowingWeapon:id==ObjectID.Drill?ObjectType.DrillTool:id==ObjectID.Sledge?ObjectType.Sledge:id==ObjectID.Hoe?ObjectType.Hoe:id==ObjectID.CopperBreastArmor?ObjectType.BreastArmor:id==ObjectID.CopperSword||id==ObjectID.IronSword?ObjectType.MeleeWeapon:id==ObjectID.LaserDrillTool?ObjectType.BeamWeapon:id==ObjectID.MiningPick?ObjectType.MiningPick:id==ObjectID.Wood||id==ObjectID.CopperOre?ObjectType.NonUsable:id==ObjectID.Ring?ObjectType.Ring:id==ObjectID.Pouch?ObjectType.Pouch:id==ObjectID.Bag?ObjectType.Bag:id==ObjectID.CopperPantsArmor?ObjectType.PantsArmor:id==ObjectID.SmallLantern?ObjectType.Lantern:id==ObjectID.WoodenShield?ObjectType.Offhand:id==ObjectID.Necklace?ObjectType.Necklace:ObjectType.Helm};
 public static Unity.Entities.Entity GetPrimaryPrefabEntity(ObjectID id,object blob,int variation)=>new(){Index=1000+(int)id};
}
public static class PlayerController {public static bool ItemIsBroken(ObjectDataCD d)=>d.amount==0;}
public class AIGoal {public string Text=>kind.ToString();public GoalKind kind;public bool IsReal=>kind!=GoalKind.None;public bool byCode;public ObjectID item;public int slot=-1,keep=-1,count;public int[] slots;public bool all;public string where="",itemName="",mode="",second="",from="",gearSet="",source="";}
public static class AIPlayerSpikeMod { public static readonly List<string> Lines = new(); public static void Log(string s) => Lines.Add(s); public static void LogError(string s, System.Exception e) => Lines.Add("ERROR " + s + " " + e.Message); public static AIAgent AiAgentOf(Unity.Entities.Entity e) => null; }
public static class AIGoals {public static int GoalRevision;public static AIGoal Goal;}
public class AIAgent {public string Id=Guid.NewGuid().ToString();public object[] Slots=new object[1];public T Get<T>(int slot) {if(Slots[slot]==null)Slots[slot]=Activator.CreateInstance(typeof(T),true);return(T)Slots[slot];}public static AIAgent Cur=new();public static AIAgent Find(string name)=>null;}
public class AIObservation {public Unity.Mathematics.float3 pos;public static AIObservation Take(Unity.Entities.World w,Unity.Entities.Entity p,bool all)=>new(){pos=AIBody.Pos(w,p)};}
public class AICandidate {public string kind,actionMode,key;public LifeSelection life;public AIInventoryMove inventory;public ObjectID itemId;public int itemVariation,itemCount;public bool progress;}
public static class AIBody {public static string HostName()=>"";public static int BagEmptySlots(Unity.Entities.World w,Unity.Entities.Entity p){int n=0;for(int i=AIInventory.MainStart(w,p);i<AIInventory.MainEnd(w,p);i++)if(AIInventory.Read(w,p,i,out var x)&&x.objectID==ObjectID.None)n++;return n;}public static ObjectID SlotItem(Unity.Entities.World w,Unity.Entities.Entity p,int slot,out bool broken){broken=false;if(!AIInventory.Read(w,p,slot,out var x))return ObjectID.None;broken=PlayerController.ItemIsBroken(x.objectData);return x.objectID;}public static Dictionary<ObjectID,int> InventoryCounts(Unity.Entities.World w,Unity.Entities.Entity p){var d=new Dictionary<ObjectID,int>();var em=w.EntityManager;if(!em.HasBuffer<ContainedObjectsBuffer>(p))return d;var b=em.GetBuffer<ContainedObjectsBuffer>(p,true);int end=MainEnd(em,p,b.Length);for(int i=0;i<end;i++){var x=b[i];if(x.objectID==ObjectID.None)continue;d.TryGetValue(x.objectID,out int n);d[x.objectID]=n+AIInventory.Quantity(x);}return d;}public static string InventoryDiff(Dictionary<ObjectID,int> a,Dictionary<ObjectID,int> b)=>"";public static Unity.Mathematics.float2 DirTo(Unity.Mathematics.float3 from,Unity.Mathematics.float2 to)=>Unity.Mathematics.float2.zero;public static int MainEnd(Unity.Entities.EntityManager em,Unity.Entities.Entity p,int len)=>Math.Min(40,len);public static Unity.Mathematics.float3 Pos(Unity.Entities.World w,Unity.Entities.Entity p)=>w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(p).Position;public static Unity.Mathematics.int2 TileOf(Unity.Mathematics.float3 p)=>new((int)p.x,(int)p.z);}
public enum SkillStatus {Running,Failed,Done,Cancelled}
public struct BodyInput {public int slot;public bool primary,secondary;public Unity.Mathematics.float2 move,face;public static BodyInput Idle=>new(){slot=-1};}
public abstract class AISkill {public static readonly List<(string Key,string Reason)> AllObservations=new();private readonly HashSet<string> _obsKeys=new();public string Name,Key,Reason;public FailureWorkKeyFact WorkKey;public FailureReasonFact Failure;public SkillEnd End;public WalkStop Stop;public WalkStopFacts StopFacts;public WalkFailWords Walk;public int Run;public float StartTime;public SkillStatus Status;public List<string> Facts=new();public List<(string Key,string Reason,bool LowerOnly)> Observations=new();public virtual bool IsWalkSkill=>false;public virtual bool HoldsDoor=>false;public virtual bool SuppressFailureReport=>false;public virtual bool FailedUnseen=>false;internal virtual bool TryGetActiveDigFillMine(out int wallObjId,out Unity.Mathematics.int2 tile){wallObjId=0;tile=default;return false;}internal virtual bool TryGetActiveRootTile(out Unity.Mathematics.int2 tile){tile=default;return false;}internal virtual bool HasDugCellFor(int wallObjId,Unity.Mathematics.float2 posXZ,float radius=2.5f)=>false;public abstract bool Start(Unity.Entities.World w,Unity.Entities.Entity p,float now);public abstract BodyInput Tick(Unity.Entities.World w,Unity.Entities.Entity p,float now);public virtual string Progress(Unity.Entities.World w,Unity.Entities.Entity p)=>"";public virtual void Cleanup(Unity.Entities.World w){}protected void ObserveOnce(string key,string reason,bool lowerOnly=false){string k=key??"";if(!_obsKeys.Add(k))return;Observations.Add((k,reason,lowerOnly));AllObservations.Add((k,reason));if(!Facts.Contains(reason))Facts.Add(reason);}public void SetWorkKey(string key,FailureWorkKeyFact workKey){Key=key??"";WorkKey=workKey;}public void SetFailure(FailureReasonFact fact){Failure=fact;Reason=fact.Text??"";}protected void PrepareFailure(string shape,string reasonTarget=null){}public FailureWorkKeyFact ResolveWorkKey()=>WorkKey.HasValue?WorkKey:FailureWorkKeyFact.Plain(Key);public FailureReasonFact ResolveFailure()=>Failure.HasValue?Failure:Walk!=null&&Walk.Owns(Reason)?Walk.ToFailureFact(Reason):FailureReasonFact.Fixed(Reason);public IReadOnlyList<string> ResolveTargets(){string target=ResolveWorkKey().ResolveTarget(ResolveFailure().ReasonTarget);return string.IsNullOrEmpty(target)?Array.Empty<string>():new[]{target};}public string NoteWalk(WalkFailWords w){Walk=w;Failure=w!=null?w.ToFailureFact(w.Reason):default;return w.Reason;}protected BodyInput Finish(SkillStatus s,string reason){Status=s;Reason=reason;return BodyInput.Idle;}protected BodyInput Finish(SkillStatus s,string reason,SkillEnd end){End=end;return Finish(s,reason);}protected BodyInput Finish(SkillStatus s,FailureReasonFact fact){SetFailure(fact);Status=s;return BodyInput.Idle;}protected BodyInput Finish(SkillStatus s,FailureReasonFact fact,SkillEnd end){End=end;return Finish(s,fact);}protected BodyInput FinishWalkFail(AIWalkStep walk,string lead,string tail="",string leadShape=null,string tailShape=null,string leadTarget=null,string tailTarget=null){var w=walk.Words(lead,tail,leadShape,tailShape,leadTarget,tailTarget);NoteWalk(w);return Finish(SkillStatus.Failed,w.Reason,walk.FailCode);}protected string Carry(AISkill child,string lead,string tail="")=>Carry(child,lead,tail,null,null,null,null);protected string Carry(AISkill child,string lead,string tail,string leadShape,string tailShape,string leadTarget=null,string tailTarget=null){var cf=child!=null?child.ResolveFailure():default;var w=WalkFailWords.Carry(child?.Walk,child?.Reason??"",lead,tail,leadShape,tailShape,leadTarget,tailTarget,cf.HasValue?cf.Shape:null,cf.HasValue?cf.ReasonTarget:null);NoteWalk(w);return w.Reason;}}
public static class AICraft {public static bool ParseItem(string text,out ObjectID item)=>Enum.TryParse((text??"").Split('#')[0],true,out item)&&item!=ObjectID.None;public static readonly List<Inventory.InventoryChangeData> Requests=new();public static bool RefuseQueue;public static readonly HashSet<string> RefuseModes=new();public static uint NextTick=1,SettledTick;public static bool QueueInventoryChange(Unity.Entities.World w,Unity.Entities.Entity p,Inventory.InventoryChangeData x){if(RefuseQueue||(x!=null&&RefuseModes.Contains(x.mode)))return false;Requests.Add(x);return true;}public static bool QueueInventoryChange(Unity.Entities.World w,Unity.Entities.Entity p,Inventory.InventoryChangeData x,out Unity.NetCode.NetworkTick posted,out string why){posted=Unity.NetCode.NetworkTick.Invalid;why="boundary";if(RefuseQueue||(x!=null&&RefuseModes.Contains(x.mode)))return false;Requests.Add(x);posted=new Unity.NetCode.NetworkTick{Value=NextTick++};return true;}public static bool UIActionSettled(Unity.Entities.World w,Unity.Entities.Entity p,Unity.NetCode.NetworkTick posted)=>posted.IsValid&&SettledTick>=posted.Value;public static Func<AIMemory.Station,List<Unity.Mathematics.int2>> TestStandsFor;public static List<Unity.Mathematics.int2> StandTilesFor(Unity.Entities.World w,Unity.Entities.Entity p,AIMemory.Station station)=>TestStandsFor!=null?TestStandsFor(station):(TestNoStands?new():(AITravel.BlockedTiles.Contains(station.tile)?new(){station.tile+new Unity.Mathematics.int2(-1,0)}:new(){station.tile}));
 /* 가방상자 실기4 결함 6: a chest closed in by walls — no walkable stand, the wall tiles round it */public static bool TestNoStands;public static List<Unity.Mathematics.int2> TestRootStands;public static List<Unity.Mathematics.int2> RootStandTilesFor(Unity.Entities.World w,Unity.Entities.Entity p,AIMemory.Station station)=>TestRootStands??new();public static List<Unity.Mathematics.int2> TestWallStands;public static List<Unity.Mathematics.int2> WallTilesFor(Unity.Entities.World w,Unity.Entities.Entity p,AIMemory.Station station)=>TestWallStands??new();}
namespace Inventory {
 public class InventorySystemGroup:Unity.Entities.ComponentSystemGroup {}
 public struct InventoryUpdateSystem {}
 public class InventoryChangeData {public string mode;public Unity.Entities.Entity fromEntity,toEntity;public int from,to,count;public Unity.Mathematics.float3 pos;}
 public sealed class Change : InventoryChangeData {}
 public static class Create {
 public static Change Swap(Unity.Entities.Entity a,Unity.Entities.Entity b,int x,int y)=>new(){mode="swap",fromEntity=a,toEntity=b,from=x,to=y};
 public static Change MoveAmount(Unity.Entities.Entity a,int x,Unity.Entities.Entity b,int y,int end,int count,bool destroy)=>new(){mode="move",fromEntity=a,toEntity=b,from=x,to=y,count=count};
 public static Change Sort(Unity.Entities.Entity a,bool player)=>new(){mode="sort",fromEntity=a};
 public static Change QuickStack(Unity.Entities.Entity a,Unity.Entities.Entity b)=>new(){mode="quickstack",fromEntity=a,toEntity=b};
 public static Change QuickStackToNearbyChests(Unity.Entities.Entity a)=>new(){mode="quickstack_nearby",fromEntity=a};
 public static Change DropItem(Unity.Entities.Entity a,int x,int count,Unity.Mathematics.float3 pos,Unity.Entities.Entity blocked)=>new(){mode="drop",fromEntity=a,from=x,count=count,pos=pos};
 public static Change MoveOrDropItem(Unity.Entities.Entity a,int x,Unity.Entities.Entity b,int y,int end,Unity.Mathematics.float3 pos)=>new(){mode="move_or_drop_item",fromEntity=a,toEntity=b,from=x,to=y,pos=pos};
 public static Change MoveOrDropAmount(Unity.Entities.Entity a,int x,Unity.Entities.Entity b,int y,int end,int count,Unity.Mathematics.float3 pos)=>new(){mode="move_or_drop_amount",fromEntity=a,toEntity=b,from=x,to=y,count=count,pos=pos};
 }}
public class AIWalkStep {public static void ClearFailedDoorCache(){}public static void ClearFailedDoorCacheFor(string agentId){}public bool Active{get;private set;}public bool HoldsDoor;public string FailReason="blocked";public SkillEnd FailCode;public static int Started;public static WalkStatus TestState=WalkStatus.Arrived;public void Start(Unity.Entities.World w,Unity.Entities.Entity p,Unity.Mathematics.int2 t,float r,float n,StallPolicy stall=default){Started++;Active=true;}public void Retarget(Unity.Entities.World w,Unity.Mathematics.int2 t,float n){}public WalkStatus Step(Unity.Entities.World w,Unity.Entities.Entity p,float n,out BodyInput input,bool? arriveNow=null,bool bypassDoorWait=false,int holdSlot=-1,Func<bool> directOk=null,Unity.Mathematics.float2 directDir=default){input=new BodyInput{slot=holdSlot};if(arriveNow==true&&(!HoldsDoor||bypassDoorWait))return WalkStatus.Arrived;return TestState;}public void Stop(){Active=false;}public WalkFailWords Words(string lead,string tail="",string leadShape=null,string tailShape=null,string leadTarget=null,string tailTarget=null)=>WalkFailWords.Of(lead,FailReason,null,null,tail,NavFail.None,null,leadShape,FailReason,null,tailShape,leadTarget??tailTarget);}
public static class AIVision {public static readonly HashSet<Unity.Mathematics.int2> HiddenTiles=new();public static bool CanSee(Unity.Mathematics.float3 p,Unity.Mathematics.float2 t)=>!HiddenTiles.Contains(new((int)t.x,(int)t.y));public static bool CanSee(Unity.Mathematics.float3 p,Unity.Mathematics.int2 t)=>!HiddenTiles.Contains(t);}
public static class AIMemory {public class Station {public ObjectID id;public Unity.Mathematics.int2 tile;}public static string Ago(long unix)=>"방금 전";}
public class SeenPlayer {public Unity.Entities.Entity entity;public string name;public bool isAi;public int health=100,maxHealth=100;public Unity.Mathematics.float3 pos;}
public static class AITeammates {
 public static List<SeenPlayer> Seen=new();
 public static List<SeenPlayer> Visible(Unity.Entities.World w,Unity.Entities.Entity p)=>Seen;
 internal static string PlayerName(Unity.Entities.EntityManager em,Unity.Entities.Entity e)=>"fixture";
 public static bool IsHostToken(string where)=>string.IsNullOrWhiteSpace(where)||string.Equals(where.Trim(),"host",StringComparison.OrdinalIgnoreCase)||where.Trim()=="호스트";
 public static bool IsSelf(Unity.Entities.Entity player,string where)=>false;
 public static string NormalizeTargetWhere(string where)=>(where??"").Trim();
 public static bool IsTargetAlive(Unity.Entities.World server,Unity.Entities.Entity target)=>true;
 public static bool MatchesSeenPlayer(string where,SeenPlayer p)=>p!=null&&(IsHostToken(where)?!p.isAi:string.Equals(p.name??"",where.Trim(),StringComparison.OrdinalIgnoreCase));
 public static bool Target(Unity.Entities.World server,Unity.Entities.Entity player,string where,out Unity.Entities.Entity target,out Unity.Mathematics.float3 pos,out string name,out bool isAi,out bool live,out float seenAt){var sp=Seen.Find(p=>MatchesSeenPlayer(where,p));if(sp!=null){target=sp.entity;pos=sp.pos;name=sp.name??"";isAi=sp.isAi;live=true;seenAt=UnityEngine.Time.realtimeSinceStartup;return true;}target=Unity.Entities.Entity.Null;pos=default;name="";isAi=false;live=false;seenAt=-1f;return false;}
}
public static class AITunnel { public sealed class MaterialPlans { } public static readonly Dictionary<ObjectID, int> ToolBonus = new(); internal static ToolShortSealInfo CheckToolShortSeal(Unity.Entities.World w, Unity.Entities.Entity p, IList<Unity.Mathematics.int2> stands) => default; }
public static class AIBasePlan { public static int TestLasting; internal static int LastingMining(Unity.Entities.World server, Unity.Entities.Entity player) => TestLasting; }   // the member's lasting mining bonus (skill, talents, worn gear)
public static class AIMiningData
{
 public const int Bare = 20;
 public static readonly Dictionary<(ObjectID id, int variation), (int bonus, float cooldown, bool consumesMana)> TestData = new();
 public static bool ItemMiningData(Unity.Entities.World server, ObjectID id, int variation, out int bonus, out float cooldown, out bool consumesMana)
 {
  if (TestData.TryGetValue((id, variation), out var d)) { bonus = d.bonus; cooldown = d.cooldown; consumesMana = d.consumesMana; return true; }
  bonus = 0; cooldown = AIHandCapabilities.DefaultPickCooldownSec; consumesMana = false; return false;
 }
}
public static class AIApproach {
    public static Func<Unity.Mathematics.int2, TunnelPlan> TestPlanForStand;
    public static Func<Unity.Mathematics.int2, string> TestWhyForStand;
    internal static TunnelPlan FirstCached(Unity.Entities.World w, Unity.Entities.Entity p, IList<Unity.Mathematics.int2> targets,
        out Unity.Mathematics.int2 stand, out string why, AITunnel.MaterialPlans materialPlans, bool walkOnly = false)
    {
        if (TestPlanForStand != null)
        {
            Calls++;
            return AIApproachSearch.FirstOfThree<Unity.Mathematics.int2, TunnelPlan>(
                targets,
                (Unity.Mathematics.int2 tile, out string note) => { note = TestWhyForStand != null ? TestWhyForStand(tile) : "길 막힘"; return TestPlanForStand(tile); },
                out stand, out why);
        }
        return FirstCached(w, p, targets as List<Unity.Mathematics.int2> ?? new List<Unity.Mathematics.int2>(targets), out stand, out why, walkOnly);
    }
    public static TunnelPlan FirstImmediate(Unity.Entities.World w,Unity.Entities.Entity p,List<Unity.Mathematics.int2> targets,out Unity.Mathematics.int2 stand,out string why)=>FirstCached(w,p,targets,out stand,out why);
    public static TunnelPlan FirstCached(Unity.Entities.World w,Unity.Entities.Entity p,List<Unity.Mathematics.int2> targets,out Unity.Mathematics.int2 stand,out string why,bool walkOnly=false){Calls++;if(TestPlanMs>0){var t=System.Diagnostics.Stopwatch.StartNew();while(t.Elapsed.TotalMilliseconds<TestPlanMs){}}if(TestPlanForStand!=null){return AIApproachSearch.FirstOfThree<Unity.Mathematics.int2,TunnelPlan>(targets,(Unity.Mathematics.int2 tile,out string note)=>{note=TestWhyForStand!=null?TestWhyForStand(tile):"길 막힘";return TestPlanForStand(tile);},out stand,out why,AIBrain.CanUseApproachPlan,AIBrain.ApproachRouteRejectWhy);}if(targets.Count==0){stand=default;why="설 수 있는 아는 칸이 없음";return null;}/* the production FirstOfThree with no stand */stand=targets[0];why=null;if(TestNoRoute)return null;var plan=new TunnelPlan{path=new List<Unity.Mathematics.int2>{stand,stand,stand}};if(!walkOnly)for(int i=0;i<TestWalls;i++)plan.walls.Add((stand,ObjectID.None,1));return plan;}
    public static TunnelPlan FirstCachedWithUnseen(Unity.Entities.World w,Unity.Entities.Entity p,IList<Unity.Mathematics.int2> targets,out Unity.Mathematics.int2 stand,out string why,out bool unseenBlocked){unseenBlocked=false;return FirstCached(w,p,targets as List<Unity.Mathematics.int2>??new List<Unity.Mathematics.int2>(targets),out stand,out why);}public static bool TestNoRoute;public static int TestWalls;/* 검수 2 N-F6: plans asked, and a cold plan cost to stand in for AIBrain.PlanC */public static int Calls;public static double TestPlanMs;public static AICandidate WalkCandidate(Unity.Mathematics.int2 t,string label,bool progress)=>new(){kind="dig",key="dig:"+t.x+","+t.y,progress=progress}   /* production AIApproach.WalkCandidate kind/key */;}
public static class AIBase {public static bool TestBlockedBaseStand;public static bool ArrivedAtBase(Unity.Entities.World w,Unity.Entities.Entity p,out float dist){var pos=AIBody.Pos(w,p);dist=Unity.Mathematics.math.distance(pos.xz,TestBlockedBaseStand?new Unity.Mathematics.float2(3,0):new Unity.Mathematics.float2(0,0));return dist<=0.5f;}public static bool AtBase(Unity.Mathematics.float3 p)=>Unity.Mathematics.math.distance(p.xz,new Unity.Mathematics.float2(0,0))<=0.5f;public static List<AICandidate> Candidates(Unity.Entities.World w,Unity.Entities.Entity p,AIObservation o,string key,AIGoal goal=null)=>new List<AICandidate>{new AICandidate{kind="dig",key="fixture:base"}};public static Unity.Mathematics.int2 BaseTile=>default;
 public const float ChestReach=2,BaseRadius=10,StandRadius=AIShareRules.BaseChestRadius;public static readonly List<ChestMem> Memories=new();
 static readonly AIWorldBaseSet _bases=new();
 public static List<ChestMem> KnownChests()=>OwnChests();
 internal static int ChestVer=>0;
 public static List<(string id,bool main,int x,int y,long unix,string by)> WorldBases()=>_bases.List();
 internal static bool InPickedBase(string where,Unity.Mathematics.int2 tile)=>AIBasePick.Parse(where,out bool main,out int x,out int y)&&_bases.InPickedBase(main,x,y,tile.x,tile.y,StandRadius,out _);
 internal static bool InMainBase(Unity.Mathematics.int2 tile)=>InPickedBase(AIBasePick.Main,tile);
 internal static bool InWorldBase(Unity.Mathematics.int2 tile)=>_bases.InAnyBase(tile.x,tile.y,StandRadius);
 internal static bool PickedBaseKnown(string where){if(!AIBasePick.Parse(where,out bool main,out int x,out int y))return false;_bases.InPickedBase(main,x,y,0,0,0,out bool known);return known;}
 public static int ErrandEndCount;public static (Unity.Mathematics.int2 tile,string why,AIGoal goal,bool failed,ErrandFailKind kind,string errandKey,bool unseen) LastErrandEnd;
 internal static void ErrandEnded(Unity.Mathematics.int2 tile,string why,AIGoal startedUnder,bool failed,ErrandFailKind kind=ErrandFailKind.Other,string errandKey="",bool unseen=false,string errandMode="",ObjectID errandItem=ObjectID.None){ErrandEndCount++;LastErrandEnd=(tile,why,startedUnder,failed,kind,errandKey,unseen);}
 public class ChestMem {public ObjectID id;public Unity.Mathematics.int2 tile;public bool placed,fromTable,tableLive,tableStale,tableFresh;public int slots,free;public long openedUnix;public Dictionary<ObjectID,int> items=new();public IReadOnlyDictionary<StackKey,int> stacks;}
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
 public static ChestMem Own(ChestView v)=>Memories.Find(m=>m.id==v.id&&Unity.Mathematics.math.all(m.tile==AIBody.TileOf(v.pos)));
 public static string ChestText(ChestMem m,Unity.Mathematics.float3 p)=>m.openedUnix==0?$"{m.id} ({m.tile.x},{m.tile.y}): 안을 아직 못 봄":$"{m.id} ({m.tile.x},{m.tile.y}): {ContentsWhen(m)} 빈 칸 {m.free}/{m.slots}, 든 것 {ItemsText(m.items)}";
 public static string ChestShape(ChestMem m)=>m.openedUnix==0?$"{m.id} (#,#): 안을 아직 못 봄":$"{m.id} (#,#): 빈 칸 #/#";
 public static ObjectID TestAlsoStorable;/* a second storable kind of a test */ public static bool StorableKind(Unity.Entities.World w,ObjectID id,int variation)=>id==ObjectID.Wood||id!=ObjectID.None&&id==TestAlsoStorable;
 /* the verbatim rule (ExtractBase.ps1) */ public static bool BareStoreTakes(Unity.Entities.World w,ObjectID id,int variation)=>ReviewBase.BareStoreTakes(w,id,variation);
 /* 제작쪽 실기결함 5: AIInventoryMenu.ScriptChestErrand reads the bag's storable items — the verbatim slice of AIBase.Storable (ExtractBase.ps1) */ public static List<(int slot, ObjectID id, int amount)> Storable(Unity.Entities.World w,Unity.Entities.Entity p,ObjectID filter)=>ReviewBase.Storable(w,p,filter);
 public static bool TestOutOfView;/* production: AIVision.CanSee */ public static List<ChestView> ChestsInView(Unity.Entities.World w,Unity.Entities.Entity p) {var result=new List<ChestView>();if(TestOutOfView)return result;using var q=w.EntityManager.CreateEntityQuery(Unity.Entities.ComponentType.ReadOnly<InventoryAutoTransferEnabledCD>(),Unity.Entities.ComponentType.ReadOnly<Unity.Transforms.LocalTransform>());using var es=q.ToEntityArray(Unity.Collections.Allocator.Temp);foreach(var e in es){var pos=w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(e).Position;result.Add(new(){entity=e,pos=pos,id=w.EntityManager.GetComponentData<ObjectDataCD>(e).objectID,dist=Unity.Mathematics.math.distance(AIBody.Pos(w,p).xz,pos.xz)});}return result;}
 public static Func<Unity.Entities.World,Unity.Entities.Entity,ChestMem> NoteOpenedOverride;
 public static void Forget(Unity.Mathematics.int2 t,string why){}
 public static int StoredTakeNoRoute(Unity.Entities.World w,ObjectID item,Unity.Mathematics.int2 t,WalkFailWords words,SkillEnd code,string key)=>-1;
 public static string StorableText(List<(int slot,ObjectID id,int amount)> bag)=>"";
 public static string StorableShape(List<(int slot,ObjectID id,int amount)> bag)=>"";
 public static ChestMem NoteOpened(Unity.Entities.World w,Unity.Entities.Entity chest){if(NoteOpenedOverride!=null)return NoteOpenedOverride(w,chest);var m=Own(new(){entity=chest,pos=w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(chest).Position,id=w.EntityManager.GetComponentData<ObjectDataCD>(chest).objectID});if(m==null)return null;
  /* as production: opening reads the actual contents into the memory */ var b=w.EntityManager.GetBuffer<ContainedObjectsBuffer>(chest);var items=new Dictionary<ObjectID,int>();int free=0;for(int i=0;i<b.Length;i++){if(b[i].objectID==ObjectID.None){free++;continue;}items.TryGetValue(b[i].objectID,out int n);items[b[i].objectID]=n+AIInventory.Quantity(b[i]);}m.items=items;m.free=free;m.slots=b.Length;m.openedUnix=DateTimeOffset.UtcNow.ToUnixTimeSeconds();return m;}
}






public static class AISlot {public const int LifeTree=0;}
namespace Unity.NetCode {public class PredictedSimulationSystemGroup:Unity.Entities.ComponentSystemGroup {}public struct NetworkTick {public uint Value;public static NetworkTick Invalid=>default;public bool IsValid=>Value!=0;}}
public sealed class MaintenanceRequest {}
public static class AIMaintenance {
 public static readonly List<AIInventoryMove> NotedMoves = new();
 public static void Reset(){ NotedMoves.Clear(); }
 public static string SlotBarrier(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static string StaleMove(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static void MovePosted(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m,Unity.NetCode.NetworkTick tick,Inventory.InventoryChangeData data){}
 public static string MoveReceiptReady(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static string MoveObservationReady(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m)=>null;
 public static void MoveObserved(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m,int amount){}
 public static void RecordUnusedTaken(Unity.Entities.World w,Unity.Entities.Entity p,int slot,ContainedObjectsBuffer item,int salvageGoalRev=0){}
 public static void NoteInventoryMove(Unity.Entities.World w,Unity.Entities.Entity p,AIInventoryMove m){ if (m != null) NotedMoves.Add(m); }
 public static void NoteSwap(int slotA,ContainedObjectsBuffer beforeA,int slotB,ContainedObjectsBuffer beforeB){}
}
// 2026-11-08 장비 상태: the wear words of a durability item (production AIGearState reads DurabilityCD from the game DB); the
// fake DB has none, so every slot shows its count only, as before
public static class AIGearState {public static string SlotState(ContainedObjectsBuffer x)=>null;public static string SlotStateShape(ContainedObjectsBuffer x)=>null;public static int MaxDurability(ContainedObjectsBuffer x)=>0;public static StockBagSlotFact BagSlot(int slot, ContainedObjectsBuffer x, int count)=>new StockBagSlotFact{Slot=slot,Item=x.objectID.ToString(),Variation=x.variation,Amount=x.amount,Count=count};public static StockWornSlotFact WornSlot(string name, int slot, ContainedObjectsBuffer x, int count)=>new StockWornSlotFact{Name=name,Slot=slot,Item=x.objectID.ToString(),Variation=x.variation,Amount=x.amount,Count=count};}

// Known-way plan and TunnelSkill stub with separate FastStarted / PlanStarted counters.
public sealed class TunnelPlan {public List<Unity.Mathematics.int2> path=new();public List<(Unity.Mathematics.int2 p,ObjectID obj,int hits)> walls=new();public Dictionary<Unity.Mathematics.int2,int> breaks=new();public bool partial,ShutLeg,noCloser,FrontAtEdge,nearFront;public string frontWords="";public bool Open=>walls.Count==0;public float EstimatedSeconds=>path.Count*0.3f;public string BlockSummary()=>walls.Count+"개";}
public sealed class TunnelSkill : AISkill
{
    public static int Started;
    public static int FastStarted;
    public static int PlanStarted;
    public static Unity.Mathematics.int2 LastTarget;
    public static bool LastWall;
    public static bool LastAllowBlockedTarget;
    public static bool LastWithNavTail;
    public static bool TestStartAtStand;
    public static WalkStatus TestFastState = WalkStatus.Arrived;
    public static bool TestFastHoldsDoor;
    public static string TestFastFailReason = "blocked";
    public static SkillEnd TestFastFailCode = SkillEnd.NoPath;
    public static NoWayFacts TestFastNoWay;
    public bool FillPending;
    public bool IsFastWalk { get; }
    private readonly Unity.Mathematics.int2 _target;
    private readonly bool _allowBlockedTarget;
    private readonly bool _withNavTail = true;
    public override bool HoldsDoor => IsFastWalk && TestFastHoldsDoor;

    public TunnelSkill(Unity.Mathematics.int2 t, bool wall, bool open, string what)
    {
        Name = "굴 파며 가기";
        _target = t;
        LastTarget = t;
        LastWall = wall;
    }

    private TunnelSkill(Unity.Mathematics.int2 t, string what, float tolerance, bool allowBlockedTarget, bool withNavTail)
    {
        Name = "걷기";
        IsFastWalk = true;
        _target = t;
        _allowBlockedTarget = allowBlockedTarget;
        _withNavTail = withNavTail;
        LastTarget = t;
        LastAllowBlockedTarget = allowBlockedTarget;
        LastWithNavTail = withNavTail;
    }

    public static TunnelSkill FastWalk(Unity.Mathematics.int2 target, string what, float tolerance = 0.45f, bool allowBlockedTarget = false, bool withNavTail = true)
        => new TunnelSkill(target, what, tolerance, allowBlockedTarget, withNavTail);

    public override bool Start(Unity.Entities.World w, Unity.Entities.Entity p, float n)
    {
        Started++;
        if (IsFastWalk)
        {
            if (!_allowBlockedTarget && !AITravel.KnownWalkable(_target))
            {
                Status = SkillStatus.Failed;
                Reason = "목표 칸이 현재 걸을 수 없는 곳";
                End = SkillEnd.None;
                Walk = null;
                return false;
            }
            FastStarted++;
            return true;
        }
        PlanStarted++;
        if (TestStartAtStand)
        {
            Status = SkillStatus.Done;
            Reason = "목표 도착";
            return false;
        }
        return true;
    }

    internal BodyInput TickFast(Unity.Entities.World w, Unity.Entities.Entity p, float n, bool arriveNow)
    {
        if (arriveNow && !HoldsDoor)
        {
            Status = SkillStatus.Done;
            Reason = "목표 도착";
            return BodyInput.Idle;
        }
        if (TestFastState == WalkStatus.Moving)
            return new BodyInput { slot = -1, move = new Unity.Mathematics.float2(1, 0) };
        if (TestFastState == WalkStatus.Failed)
        {
            var tail = _withNavTail ? " (길찾기 mod-astar)" : "";
            var words = WalkFailWords.Of("", TestFastFailReason, TestFastNoWay?.KeyWords, TestFastNoWay?.VisibleHead, tail, NavFail.NoWay, TestFastNoWay);
            NoteWalk(words);
            return Finish(SkillStatus.Failed, words.Reason, TestFastFailCode);
        }
        Status = SkillStatus.Done;
        Reason = "목표 도착";
        return BodyInput.Idle;
    }

    public override BodyInput Tick(Unity.Entities.World w, Unity.Entities.Entity p, float n)
    {
        if (IsFastWalk) return TickFast(w, p, n, false);
        Status = SkillStatus.Done;
        return BodyInput.Idle;
    }

    public override string Progress(Unity.Entities.World w, Unity.Entities.Entity p) => "fixture";
}
public static class AITestSwitches {public static bool ChestSortActive;}
public static class AIFood {public static bool ShouldStopUseOnFullHunger(Unity.Entities.World server,Unity.Entities.Entity player,ObjectID id,int variation,int consumedSoFar,int goalCount)=>false;}
public static class AIExperience {public static int Meals;public static string OpenRunId="";public static readonly List<(string run,string mode,string item,Unity.Mathematics.int2 tile)> ChestOks=new();public static string CurrentOpenRunId()=>OpenRunId;public static void ChestOk(string postedRun,string mode,string item,Unity.Mathematics.int2 tile)=>ChestOks.Add((postedRun,mode,item,tile));public static void Ate(Unity.Entities.World server,Unity.Entities.Entity player,ObjectID id,int variation,int n=1){Meals++;}}
// a member with no gear set
public static class AIGearSets {internal static string NameOf(int preset)=>"";internal static bool HasSet(int preset)=>false;internal static bool HasSets=>false;internal static int PresetOf(string name)=>string.IsNullOrEmpty(name)?-1:-2;internal static string CheckName(Unity.Entities.World w,Unity.Entities.Entity p,string name)=>"세팅이 아직 없음";internal static void Picked(Unity.Entities.World w,Unity.Entities.Entity p,AIGoal g){}internal static string PickDone(Unity.Entities.World w,Unity.Entities.Entity p,string name)=>null;internal static string CheckPick(Unity.Entities.World w,Unity.Entities.Entity p,string name)=>"세팅이 아직 없음";internal static void NoteHand(Unity.Entities.World w,Unity.Entities.Entity p,AIGoal g){}}
public static class AIPlanner {
    public static class Cur { public static readonly AIPlanQueue Plan = new(); }
    public static readonly AIBagLock Locks = new(); internal static int LockKeep(string item) => Locks.KeepOf(item);
    public static bool PlanOwns(string source) => Cur.Plan.Owns(source);
    internal static GearFacts UnusedMatch(Unity.Entities.World server, Unity.Entities.Entity player, Unity.Entities.Entity chest = default) => null;
    public static bool Salvaging;internal static bool SalvagingGoal(AIGoal g)=>Salvaging&&g!=null;internal static void OnCoopItemDelivered(string fromId,string toId,string itemId,int count,float now){}internal static void OnGiveInterceptedByOther(string fromId,string takerId,string intendedName,string itemId,int count,float now){}public static readonly List<(string Name,string Key,string Shape,string Reason,string[] Targets,string Goal,float Now)> RecordedFailures=new();public static void RecordFailure(string name,string normKey,string shape,string reason,IReadOnlyList<string> targets,string goal,float now)=>RecordedFailures.Add((name,normKey,shape,reason,targets==null?Array.Empty<string>():targets.ToArray(),goal,now));}
public static partial class AIBrain {public static bool AutoTidyTried,BagTidyRunning;public static void ResetBagTidyState(){AutoTidyTried=false;BagTidyRunning=false;}internal static void NoteBagTidyStart(Unity.Entities.World w,Unity.Entities.Entity p,bool? knownFull=null){BagTidyRunning=true;if((knownFull??AIInventory.CarriedBagFull(w,p))==true)AutoTidyTried=true;}internal static void NoteBagTidyEnd(){BagTidyRunning=false;}internal static bool GoalPinsSlot(AIGoal g,int slot){if(g==null||slot<0)return false;if((AIInventory.OwnsGoal(g)||g.kind==GoalKind.Maintenance)&&g.slot==slot)return true;if(g.kind==GoalKind.Maintenance&&g.slots!=null)for(int i=0;i<g.slots.Length;i++)if(g.slots[i]==slot)return true;return false;}internal static bool CanUseApproachPlan(TunnelPlan p)=>p!=null&&AIDestApproachRules.CanUseApproachRoute(true,p.partial,p.ShutLeg,p.noCloser,p.FrontAtEdge,p.nearFront);internal static string ApproachRouteRejectWhy(TunnelPlan p,string fallback)=>AIDestApproachRules.FormatRouteRejectWhy(p!=null,p!=null&&p.noCloser,p!=null&&p.ShutLeg,p?.frontWords,fallback);}
// 공용생활 커밋 6–7 (검수 impl-2 9): the 공용 ledger hooks AIInventory calls
public static class AIShare {public static readonly List<string> Notes=new();public static int TestQuota = int.MaxValue, TestNearbyQuota, TestCutWrites, TestQuotaUpdates;
 public static ShareCount UsableNear(string item)=>new ShareCount { UsableNow=TestNearbyQuota };
 public static ShareCount Usable(string item)=>new ShareCount { UsableNow=TestQuota };
 public static int ChestTakeAllowed(string item,int cx,int cy,int inChest,int want,out string why,bool record=true,bool ignoreNoWay=false){why=null;if(record){TestQuotaUpdates++;if(TestQuota < want)TestCutWrites++;}return System.Math.Min(TestQuota,want);}public static void NoteStored(Unity.Entities.World w,Unity.Entities.Entity chest,ObjectID item,int n,int fromSlot=-1,int variation=0,int chestSlot=-1)=>Notes.Add($"stored {item} {n}");public static void NoteTaken(Unity.Entities.World w,Unity.Entities.Entity chest,ObjectID item,int n,bool skipUnusedMark=false,int toSlot=-1,int chestSlot=-1,int variation=0)=>Notes.Add($"taken {item} {n}");public static bool TestDeepKept;internal static string SalvageKeptAt(Unity.Entities.World w,Unity.Entities.Entity chest,int chestSlot,ObjectID item,int variation,GearFacts matched)=>TestDeepKept?"심층이 남긴 장비라 꺼내지 않음":null;internal static ChestRoleTable UnusedMainRoles(Unity.Entities.World server,out string mainId){mainId=null;return null;}public static void NoteGaveAway(Unity.Entities.World w,Unity.Entities.Entity player,ObjectID item,int n,string receiver,int fromSlot=-1,int variation=0)=>Notes.Add($"gave {item} {n} {receiver}");public static long NowUnixMs=>0;public static bool TakeCutSince(string item,long sinceMs,out string where,out int othersHeld){where=null;othersHeld=0;return false;}internal static bool PickupDoneShort(string item,string chest,int want,int moved,out string note){note=null;return false;}public static bool QuickStackOff(Unity.Entities.World w,IList<Unity.Entities.Entity> chests)=>false;public static List<ShareBase> SharedBases(){var l=new List<ShareBase>();foreach(var b in AIBase.WorldBases())l.Add(new ShareBase(b.id,b.main,b.x,b.y));return l;}public static bool SameBase(float x,float y,float x2,float y2)=>true;public static bool PrepStoreOk(Unity.Entities.World w,int x,int y)=>true;public static bool ChestPrepCraftOk(Unity.Entities.World w,Unity.Entities.Entity p,ObjectID ci,string where)=>true;public static bool ChestPrepPlaceOk(Unity.Entities.World w,Unity.Entities.Entity p,ObjectID ci)=>true;public static bool StoreRoledChests(Unity.Entities.World w,Unity.Entities.Entity p,List<ObjectID> items,out List<(AIBase.ChestMem m,ObjectID it)> picks, ChestBlocks blocks=null){picks=new();return false;}public static bool StoreRoledChestsMain(Unity.Entities.World w,Unity.Entities.Entity p,List<ObjectID> items,out List<(AIBase.ChestMem m,ObjectID it)> picks, ChestBlocks blocks=null){picks=new();return false;}public static System.Func<string,List<(AIBase.ChestMem m,ObjectID it)>> TestRoledFor;public static bool StoreRoledChestsFor(Unity.Entities.World w,Unity.Entities.Entity p,string where,List<ObjectID> items,out List<(AIBase.ChestMem m,ObjectID it)> picks, ChestBlocks blocks=null){picks=TestRoledFor?.Invoke(where);if(picks!=null)return true;picks=new();return false;}}
public static class AIBaseStockReader {public static readonly BaseStockState State=new();public static int TestReadOne;public static void ReadOne(Unity.Entities.World w,Unity.Entities.Entity chest,string why){TestReadOne++;}public static string BaseOf(int x,int y)=>null;}
public static class AIChestPair {public struct PickScope : IDisposable {public void Dispose(){}} public static PickScope Pick(Unity.Entities.World w,Unity.Entities.Entity p)=>default;public static AIBase.ChestView Visible(Unity.Entities.World w,Unity.Entities.Entity p,AIBase.ChestMem memory,bool own=true)=>memory==null||w==null?null:AIBase.ChestsInView(w,p).Find(c=>c.id==memory.id&&Unity.Mathematics.math.all(AIBody.TileOf(c.pos)==memory.tile)&&(!own||AIBase.Own(c)!=null));}
public static class AITravel {public static readonly HashSet<Unity.Mathematics.int2> BlockedTiles = new();public static readonly HashSet<Unity.Mathematics.int2> UnknownTiles = new();public static bool Known(Unity.Mathematics.int2 t)=>!UnknownTiles.Contains(t);public static bool KnownWalkable(Unity.Mathematics.int2 t)=>!BlockedTiles.Contains(t);public static int ObservedCount=>0;}
public static class AIEdge {public static Unity.Mathematics.int2 StandTile(Unity.Entities.World w,Unity.Mathematics.float3 pos)=>AIBody.TileOf(pos);}
public struct DoorFact {public Unity.Entities.Entity Entity;public ObjectID Id;public Unity.Mathematics.int2 Tile;public int Variation;public DoorKind Kind;public bool IsOpen,IsPowered,IsActivating,IsIndestructible,HasAutoTrigger,CircuitInspected;public Unity.Mathematics.int2 TriggerTile;public float TriggerRadius;public string CircuitNote;}
public static class AIObjects {public static HashSet<Unity.Mathematics.int2> BlockedInView(Unity.Entities.World w,Unity.Entities.Entity p,out string note){note=null;return new();}public static HashSet<Unity.Mathematics.int2> BlockedStaticInView(Unity.Entities.World w,Unity.Entities.Entity p)=>new();}
public static class AIDoorFacts {public static Dictionary<Unity.Mathematics.int2,(Unity.Entities.Entity e,ObjectID id,int variation)> InWindowLastByTile(Unity.Entities.World w,Unity.Mathematics.int2 center,int radius)=>new();public static Dictionary<Unity.Mathematics.int2,DoorFact> InWindowFactsLastByTile(Unity.Entities.World w,Unity.Mathematics.int2 center,int radius)=>new();}
public struct AutoPickUpItemCD {public float pickupDistance;}
public class AITileReader {public AITileReader(Unity.Entities.World w){}public bool Walkable(Unity.Mathematics.int2 p)=>true;}
public static class AIWayLayer {internal static class Memory {public static int PlanResultCalls;internal static WayPlanSays PlanResult(Unity.Mathematics.int2 t,TunnelPlan p,string key,ref string why){PlanResultCalls++;return AIWayMemory.PlanSays(p!=null,false,false,false);}internal static int ChestRank(Unity.Mathematics.int2 t)=>0;internal static void NoteChestToolSeal(Unity.Mathematics.int2 t,int need,int tested,(int x,int y)[] tiles,string why){}} internal static class Facts {internal static string ErrandRouteWords(Unity.Entities.World w,Unity.Entities.Entity p,Unity.Mathematics.int2 t,TunnelPlan plan)=>$"아는 길 {plan.path.Count}칸, 부술 벽 {plan.walls.Count}개, 예상 약 {System.Math.Max(1,(int)System.Math.Round(plan.EstimatedSeconds))}초";}}
public static class AIChestWay {public static readonly List<Unity.Mathematics.int2> FoundAt=new();public static readonly List<Unity.Mathematics.int2> PlanFoundAt=new();internal static void Found(Unity.Mathematics.int2 t)=>FoundAt.Add(t);internal static void PlanFound(Unity.Mathematics.int2 t)=>PlanFoundAt.Add(t);public static bool Reaches(TunnelPlan p)=>p!=null;public static ChestWay Of(Unity.Mathematics.int2 t)=>default;}
public static class AIChestStock {public static bool TestNoWay; public static bool NoWayAt(int x,int y)=>TestNoWay;public static StockPart Near(Unity.Mathematics.int2 at,string key,AIStockScope.NearKind kind)=>AIStockScope.Part(AIStockScope.NearKey(key),AIStockScope.NearLabel(kind),new List<StockChest>(),false);public static AIBase.ChestMem MemAt(int x,int y)=>AIBase.KnownChests().Find(m=>m!=null&&m.tile.x==x&&m.tile.y==y);}
public sealed class FacilityPickupSuppressPreSystem {}
