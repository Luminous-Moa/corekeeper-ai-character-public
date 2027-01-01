using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
namespace Pug.UnityExtensions { }
namespace PugTilemap { public enum TileType { none, wall, bigRoot, groundSlime, chrysalis } public struct TileCD { public int tileset; public TileType tileType; } }
namespace Unity.Collections { public enum Allocator { Temp } }
namespace Unity.Transforms { public struct LocalTransform { public float3 Position; } }
namespace Unity.Physics { }
namespace UnityEngine { public static class Time { public static float realtimeSinceStartup; public static int frameCount; } }
namespace Unity.Entities
{
    public class World { public EntityManager EntityManager = new EntityManager(); }
    public struct Disabled { }
    public struct ComponentType { public Type Type; public static ComponentType ReadOnly<T>() => new ComponentType { Type=typeof(T) }; }
    public class EntityManager
    {
        public readonly Dictionary<(Entity,Type),object> Data=new Dictionary<(Entity,Type),object>();
        public void Set<T>(Entity e,T value) => Data[(e,typeof(T))]=value;
        public void Buffer<T>(Entity e,params T[] values) => Data[(e,typeof(T))]=values;
        public bool Exists(Entity e)=>Data.Keys.Any(k=>k.Item1==e);
        public void Remove(Entity e) { foreach(var key in Data.Keys.Where(k=>k.Item1==e).ToArray())Data.Remove(key); }
        public bool HasComponent<T>(Entity e)=>Data.ContainsKey((e,typeof(T)));
        public bool HasBuffer<T>(Entity e)=>Data.ContainsKey((e,typeof(T)));
        public bool IsComponentEnabled<T>(Entity e)=>HasComponent<T>(e);
        public T GetComponentData<T>(Entity e)=>(T)Data[(e,typeof(T))];
        public T[] GetBuffer<T>(Entity e,bool ro)=>(T[])Data[(e,typeof(T))];
        public Query CreateEntityQuery(params ComponentType[] types) => new Query(Data.Keys.Select(k=>k.Item1).Distinct().Where(e=>types.All(t=>Data.ContainsKey((e,t.Type)))));
    }
    public class Query : IDisposable
    {
        readonly IEnumerable<Entity> values;public Query(IEnumerable<Entity> entities){values=entities;}
        public TempEntities ToEntityArray(Unity.Collections.Allocator a)=>new TempEntities(values.ToArray());
        public void Dispose() { }
    }
    public class TempEntities : List<Entity>,IDisposable { public TempEntities(IEnumerable<Entity> values):base(values){} public void Dispose(){} }
    public struct Entity : IEquatable<Entity>
    {
        public int Index, Version;
        public static Entity Null => default;
        public bool Equals(Entity other) => Index == other.Index && Version == other.Version;
        public override bool Equals(object other) => other is Entity e && Equals(e);
        public override int GetHashCode() => Index ^ Version;
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }
}
namespace Unity.Mathematics
{
    public struct int2 : IEquatable<int2>
    {
        public int x,y; public int2(int a,int b) {x=a;y=b;}
        public bool Equals(int2 other)=>x==other.x&&y==other.y;
        public override bool Equals(object other)=>other is int2 p&&Equals(p);
        public override int GetHashCode()=>x*37+y;
        public static readonly int2 zero = new int2(0, 0);
        public static bool operator ==(int2 a,int2 b)=>a.Equals(b);
        public static bool operator !=(int2 a,int2 b)=>!a.Equals(b);
        public static implicit operator float2(int2 p)=>new float2{x=p.x,y=p.y};
        public static int2 operator +(int2 a,int2 b)=>new int2(a.x+b.x,a.y+b.y);
        public static int2 operator -(int2 a,int2 b)=>new int2(a.x-b.x,a.y-b.y);
        public override string ToString()=>x+","+y;
    }
    public struct float2 { public float x,y; public float2(float a,float b){x=a;y=b;}public static float2 zero=>default; }
    public struct float3 { public float x,y,z; public float3(float a,float b,float c){x=a;y=b;z=c;} public float2 xz=>new float2{x=x,y=z};public static float3 zero=>default; }
    public static class math { public static bool all(bool b)=>b; public static float distance(float2 a,float2 b)=>(float)Math.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y));public static float2 normalize(float2 p){float d=distance(p,default);return d==0?default:new float2(p.x/d,p.y/d);}public static int max(int a,int b)=>Math.Max(a,b);public static float max(float a,float b)=>Math.Max(a,b);public static int abs(int v)=>Math.Abs(v);public static int2 abs(int2 p)=>new int2(Math.Abs(p.x),Math.Abs(p.y));public static int cmax(int2 p)=>Math.Max(p.x,p.y); }
}
public enum ObjectID { None, CopperOre, Wood, Mushroom, WallDirtBlock }
#if !NATIVE_BOUNDARY
public enum FillKind : byte { None = 0 }
public enum SkillEnd { None, NoPath, Stuck, Timeout, Down, Killed, TargetGone }
public sealed class AILegHint { }
public enum NavFail { None } public enum WalkStop { None } public sealed class WalkStopFacts { public WalkStop Kind; } public sealed class NoWayFacts { } public sealed class WalkEnd { }   // the walk end values AISkill.cs / WalkFailWords.cs carry (Core/AIWalkEnd.cs, Core/AINoWay.cs: not linked here)
#endif
public static partial class AIBrain
{
    public const float ExecutionReviewSeconds = 2f;
    public static bool DestApproachWalkOnly;
    public static bool DestApproachWalkOnlyForBody;
    public static bool GatherMoreOnActive;
    public static bool GatherMoreHasWorkingPickValue = true;
    public static bool GatherMoreHasWorkingPick(World server, Entity player, bool wall = true) => GatherMoreHasWorkingPickValue;
    public static void ObserveExecution(string reason, AISkill source = null, bool notifyUpper = false, bool lowerOnly = false, bool isLifeResult = false, string obsKey = null) { }
    public static bool TryOreObject(World w,int ts,out ObjectID item){item=ObjectID.CopperOre;return true;}
}
public struct ObjectDataCD { public ObjectID objectID;public int variation; }
public struct HealthCD { public int health; }
public struct EntityDestroyedCD { }
public struct PlayerGraveCD { }
public enum PickUpItemState { OnGround, IsBeingPickedUp, ForcePickUp, HasBeenPickedUp }
public struct PickUpItemCD { public PickUpItemState state; public Entity targetEntity; }
public struct ContainedObjectsBuffer { public ObjectID objectID; public int variation, amount; }
public class AIObservation
{
    public float3 pos;
    public List<(int2 p, int tileset, bool ore, int oreTileset, bool immune)> wallTiles = new List<(int2,int,bool,int,bool)>();
    public List<(int2 p, int tileset)> rootTiles = new List<(int2,int)>();
    public List<(ObjectID id, float3 pos, float dist)> objects = new List<(ObjectID,float3,float)>();
    public List<(ObjectID id, int amount, float3 pos, float dist)> items = new List<(ObjectID,int,float3,float)>();
    public static AIObservation Take(World w, Entity p, bool tiles)
    {
        var result = new AIObservation();
        foreach (var entry in w.EntityManager.Data)
            if (entry.Key.Item2 == typeof(ContainedObjectsBuffer))
            {
                var array=(ContainedObjectsBuffer[])entry.Value;
                if(array.Length>0) result.items.Add((array[0].objectID,array[0].amount,w.EntityManager.GetComponentData<Unity.Transforms.LocalTransform>(entry.Key.Item1).Position,0));
            }
        return result;
    }
}
public enum GoalKind { None, Explore, Gather, Home, Goto, Follow, Grave, Farm, Maintenance, Place, Smelt, Cook, Craft, Hunt, Pickup, ClearFloor }
public sealed class GoalRefFact { public string Text = ""; }
public class AIGoal { public GoalKind kind; public ObjectID item;public int count, startCount, maxCount=-1; public bool IsReal => kind != GoalKind.None; public string Text => kind + " " + item + " " + count; public GoalRefFact Ref => new GoalRefFact { Text = Text }; }
public static partial class AIGoals { public static AIGoal Goal = new AIGoal(); public static int GoalRevision; }
public static class AIExpedition
{
    public static IReadOnlyList<ExpeditionLimit> Limits;
    public static long Gathered(AIGoal g,int net)=>Math.Max(0,net);
    public static bool HasActiveLimits() => ActiveLimits().Count > 0;
    public static IReadOnlyList<ExpeditionLimit> ActiveLimits()
    {
        if(Limits!=null)return Limits;
        var g=AIGoals.Goal;AIBody.Bag.TryGetValue(g.item,out int current);
        return g.kind==GoalKind.Gather&&g.maxCount>=0 ? new[]{new ExpeditionLimit{OrderId=17,Item=g.item.ToString(),Maximum=g.maxCount,Acquired=Math.Max(0,current-g.startCount)}} : Array.Empty<ExpeditionLimit>();
    }
}
public class AICandidate
{
    public string[] resources;
    public string kind,key,targetLabel,actionMode;public int2 tile;public Entity entity;
    public ObjectID itemId; public bool progress;public AIGatherSelection gather;
    public List<int2> tiles;
    public List<ObjectID> gives; public bool hungerFood;   // review 막음-2 (real AICandidate has these)
    public bool explosiveWall;
    public bool toolShort;
    public int tileType, tileset;
}
public static class AIVision
{
    public static HashSet<int2> Hidden=new HashSet<int2>();
    public static bool CanSee(float3 pos,int2 tile)=>!Hidden.Contains(tile);
    public static bool CanSee(float3 pos,float2 tile)=>!Hidden.Contains(new int2((int)tile.x,(int)tile.y));
}
public static partial class AIBody
{
    public static Dictionary<ObjectID,int> Bag=new Dictionary<ObjectID,int>();public static bool Room=true;
    public static float3 Position;
    public static float3 Pos(World w,Entity p)=>Position;
    public static int2 TileOf(float3 pos)=>new int2((int)pos.x,(int)pos.z);
    public static bool BagHasRoomFor(World w,Entity p,ObjectID id)=>Room;
    public static Dictionary<ObjectID,int> InventoryCounts(World w,Entity p)=>new Dictionary<ObjectID,int>(Bag);
}
public partial class AITileReader
{
    public struct Wall { public int tileset,oreTileset; public bool ore; }
    public static Dictionary<int2,Wall> Walls=new Dictionary<int2,Wall>();
    public static Dictionary<int2,int> Roots=new Dictionary<int2,int>();
    public AITileReader(World world) { }
    public bool HasWall(int2 p,out PugTilemap.TileCD tile,out bool ore,out int oreTileset)
    { bool exists=Walls.TryGetValue(p,out var w);tile=new PugTilemap.TileCD{tileset=w.tileset,tileType=PugTilemap.TileType.wall};ore=w.ore;oreTileset=w.oreTileset;return exists; }
    public List<PugTilemap.TileCD> Layers(int2 p)=>Roots.TryGetValue(p,out int ts)?new List<PugTilemap.TileCD>{new PugTilemap.TileCD{tileset=ts,tileType=PugTilemap.TileType.bigRoot}}:new List<PugTilemap.TileCD>();
}
public static partial class AIWallData
{
    internal readonly struct TileMap { }
    public static int TestReduction;
    public static bool TryGet(World w,int ts,out int hp,out int red,out ObjectID item){hp=10;red=TestReduction;item=ObjectID.WallDirtBlock;return true;}
}
public sealed class HoeFloorRequest
{
    public List<int2> Targets;
    public ObjectID FilterItem;
    public Func<int2, bool> InArea;
    public bool WaitPull;
    public Func<int> LiveMaxGain;
    public string Key;
    public Action<int2, List<int2>, string> OnPress;
}
public class HoeFloorSkill : PhysicalBoundarySkill
{
    public HoeFloorSkill(HoeFloorRequest req) : base(w => { }) { Name = "자연 바닥 채집"; Key = req?.Key ?? "hoe_tile"; }
}
public static class AIHoeFloor
{
    public static bool HasWorkingHoeValue = true;
    public static bool HasWorkingHoe(World w, Entity p) => HasWorkingHoeValue;
    internal static bool TryNaturalFloorAt(World w, AITileReader tr, AIWallData.TileMap map, int2 tile, out PugTilemap.TileType tileType, out int tileset, out ObjectID itemId, out bool immune)
    { tileType = PugTilemap.TileType.none; tileset = 0; itemId = ObjectID.None; immune = false; return false; }
    public static HoeFloorRequest GatherRequest(int2 tile, ObjectID item, string key)
        => new HoeFloorRequest { Targets = new List<int2> { tile }, FilterItem = item, WaitPull = true, Key = !string.IsNullOrEmpty(key) ? key : $"hoe_tile:{tile.x},{tile.y}" };
}
public static partial class AIWayLayer
{
    public static Func<int2, ObjectID, bool> PlacedWall;
    public static Func<int2, ObjectID, bool> PlacedWallCloser(World w, Entity p) => PlacedWall ?? ((t, o) => false);
}
public class PhysicalBoundarySkill : AISkill
{
    private readonly Action<World> finish;
    public PhysicalBoundarySkill(Action<World> a){finish=a;Name="world boundary";}
    public override bool Start(World w,Entity p,float n)=>true;
    public override BodyInput Tick(World w,Entity p,float n){finish(w);return Finish(SkillStatus.Done,"world observation");}
}
#if !NATIVE_BOUNDARY
public class MineSkill : PhysicalBoundarySkill
{
    public MineSkill(int2 tile,bool ore):base(w=>{AITileReader.Walls.Remove(tile);AIBody.Bag.TryGetValue(ObjectID.CopperOre,out int n);AIBody.Bag[ObjectID.CopperOre]=n+2;}){}
}
public class RootSkill : PhysicalBoundarySkill { public RootSkill(int2 tile):base(w=>AITileReader.Roots.Remove(tile)){} }
public class BreakSkill : PhysicalBoundarySkill { public BreakSkill(Entity e):base(w=>w.EntityManager.Remove(e)){} public bool GoneByOther; public static bool GoneOther(AISkill s) => s is BreakSkill b && b.GoneByOther; }   // GoneOther as in AIBreakSkills.cs
public class TunnelSkill : PhysicalBoundarySkill
{
    public TunnelSkill(int2 tile, string what) : base(w => { }) { Name = "걷기"; Key = $"goto:{tile.x},{tile.y}"; }
    public static TunnelSkill FastWalk(int2 target, string what, float tolerance = 0.5f, bool allowBlockedTarget = false, bool withNavTail = true)
        => new TunnelSkill(target, what);
}
// rootfast: the drops of a cut root (AIBreakSkills.cs RootPull), here only what AIGathering.cs calls
internal static class RootPull
{
    public static readonly List<(float t,string what)> Nexts=new List<(float,string)>(); public static string Flying="";
    public static readonly List<string> Sources=new List<string>();
    public static void NextStart(float now,string what,string src=null){Nexts.Add((now,what));if(src!=null)Sources.Add(src);}
    public static string FlyingText()=>Flying;
    public static string FlyingShape()=>Flying;
    // 목표 넘침 (impl-fix.md): the hold lines the group writes (the real one logs them); the production runtime's goal read
    public static readonly List<string> Holds=new List<string>(); public static void HoldLog(string line)=>Holds.Add(line);
    public static bool Goal(World w,Entity p,out long count,out long progress,out long flying){count=progress=flying=0;return false;}
    // as AIBreakSkills.cs: a visible drop within 1.5 of the tile, not picked up, not flying into this player's bag
    public static bool DropLeft(World w,Entity p,int2 tile)
    {
        var em=w.EntityManager;
        foreach(var e in em.CreateEntityQuery(ComponentType.ReadOnly<PickUpItemCD>(),ComponentType.ReadOnly<ContainedObjectsBuffer>(),ComponentType.ReadOnly<Unity.Transforms.LocalTransform>()).ToEntityArray(Unity.Collections.Allocator.Temp))
        {
            var pos=em.GetComponentData<Unity.Transforms.LocalTransform>(e).Position; var pick=em.GetComponentData<PickUpItemCD>(e);
            if(math.distance(pos.xz,tile)>1.5f)continue;
            var c=em.GetBuffer<ContainedObjectsBuffer>(e,true);
            // the Core rule the real one uses (검수 F2: only IsBeingPickedUp toward me is let fly)
            var pull=AIRootFast.PullOf(pick.targetEntity==p,pick.state==PickUpItemState.ForcePickUp,pick.state==PickUpItemState.IsBeingPickedUp);
            if(c.Length==0||c[0].objectID==ObjectID.None||!AIRootFast.LeftForRecovery(pick.state==PickUpItemState.HasBeenPickedUp,pull))continue;
            if(AIHubPolicyGame.ShouldSkipRecoveryDrop(w,p,pos,e,c[0].objectID))continue;
            return true;
        }
        return false;
    }
}
#endif
public static partial class AIEdge
{
    public static readonly HashSet<int2> Edge=new HashSet<int2>(); public static readonly HashSet<int2> BaseAreaGatherWalls=new HashSet<int2>(); public static bool IsEdgeTile(int2 t)=>Edge.Contains(t); public static bool AnyIsEdgeTile(int2 t)=>IsEdgeTile(t); public static bool IsProtectedWall(int2 t)=>Edge.Contains(t); public static bool IsProtectedGatherWall(int2 t)=>IsProtectedWall(t)||BaseAreaGatherWalls.Contains(t);
    public static bool PlanActive=true; public static readonly HashSet<int2> Shared=new HashSet<int2>();
    public static readonly Dictionary<int2,string> Refuse=new Dictionary<int2,string>();
    public static string RootJoinRefusal(int2 t)=>PlanActive&&Refuse.TryGetValue(t,out var w)?w:null;
    public static bool IsProtectedRoot(int2 t)=>RootJoinRefusal(t)!=null||AnyIsEdgeTile(t);
}
public partial class TunnelPlan
{
    public List<int2> path=new List<int2>(); public List<(int2 p,ObjectID obj,int hits)> walls=new List<(int2,ObjectID,int)>();
    public int totalHits,damage,toolShortSeen;public string damageNote="";
    public string WallSummary()=>"observed route";public string RiskText(World w)=>"";
}
public static partial class AITunnel
{
    public static int SyncPlanCalls;
    public static bool LastUnseenBlocked;
    public static string LastReasonShape = "";
    public static TunnelPlan Next=new TunnelPlan();
    public static TunnelPlan Plan(World w,Entity p,int2 t,out string why,int damage=-1,bool allowEdge=false,bool walkOnly=false,bool noExplosive=false,Func<int2,ObjectID,bool> closeWall=null,AILegHint legHint=null,Func<int2,FillKind,bool> banFill=null,bool strictEdge=false,int maxFills=-1,(int x,int y,int r)[] extraAvoidZones=null){SyncPlanCalls++;why="controlled route boundary";return Next;}
}
public enum WalkStatus { Moving, Arrived, Failed }
public readonly struct StallPolicy { }
public sealed class AIWalkStep
{
    public static void ClearFailedDoorCache() { }
    public static void ClearFailedDoorCacheFor(string agentId) { }
    public static WalkStatus NextStepResult = WalkStatus.Arrived;
    public static float2 NextMove = new float2(1f, 0f);
    public static SkillEnd NextFailCode = SkillEnd.None;
    public static string NextFailReason = "";
    public static NavFail NextNavFail = NavFail.None;
    public static NoWayFacts NextNoWay;
    public static int StepCalls;
    public static Func<(int x, int y, int r)[]> AvoidZonesFor;
    public Func<(int x, int y, int r)[]> ZonesOverride;
    public static bool NextThroughZones;
    public static List<int2> NextRemainingPath;
    internal bool ThroughZones => NextThroughZones;
    internal List<int2> RemainingPath() => NextRemainingPath;
    public bool Active { get; private set; }
    public bool HoldsDoor;
    public string FailReason = "", Mode = "mod-astar";
    public SkillEnd FailCode;
    public NavFail NavFail;
    public NoWayFacts NoWay;
    public int StuckCount, Replans;
    public void Start(World w, Entity p, int2 t, float d, float now, StallPolicy stall = default) { Active = true; FailReason = ""; FailCode = SkillEnd.None; NavFail = NavFail.None; NoWay = null; }
    public void Retarget(World w, int2 t, float now) { }
    public WalkStatus Step(World w, Entity p, float n, out BodyInput input, bool? arriveNow = null, bool bypassDoorWait = false, int holdSlot = -1, Func<bool> directOk = null, float2 directDir = default)
    {
        StepCalls++;
        input = new BodyInput { slot = holdSlot };
        if (NextStepResult == WalkStatus.Moving) { input.move = NextMove; return WalkStatus.Moving; }
        if (NextStepResult == WalkStatus.Failed) { FailCode = NextFailCode; FailReason = NextFailReason; NavFail = NextNavFail; NoWay = NextNoWay; Active = false; return WalkStatus.Failed; }
        return WalkStatus.Arrived;
    }
    public void Stop() { Active = false; }
#if NATIVE_BOUNDARY
    public WalkFailWords Words(string lead, string tail = "", string leadShape = null, string tailShape = null, string leadTarget = null, string tailTarget = null)
        => WalkFailWords.Of(lead, FailReason, NoWay?.KeyWords, NoWay?.VisibleHead, tail, NavFail, NoWay, leadShape, FailReason, NoWay?.KeyWords, tailShape, leadTarget ?? tailTarget);
#else
    public WalkFailWords Words(string lead, string tail = "", string leadShape = null, string tailShape = null, string leadTarget = null, string tailTarget = null)
        => WalkFailWords.Of(lead, FailReason, null, null, tail, NavFail.None, null, leadShape, FailReason, null, tailShape, leadTarget ?? tailTarget);
#endif
}
public static class AIFarmRoots {public static void Ended(AISkill skill){}}   // GatherSkill.CloseChild: a field plot's root cut counted by the farm goal
public static class AIFarm
{
 public struct Crop {public Entity e;public ObjectID id,harvest;public int n;public bool ripe;}
 public static Dictionary<int2,Crop> Crops=new Dictionary<int2,Crop>();
 public static Dictionary<int2,Crop> CropsInView(World w,float3 p)=>Crops;
}
public static class AIHubPolicyGame
{
 public static Func<Entity, ObjectID, bool> TestSkipDrop;
 public static bool ShouldSkipRecoveryDrop(World server, Entity player, float3 dropPos, Entity dropEntity, ObjectID itemId)
     => itemId != ObjectID.None && TestSkipDrop != null && TestSkipDrop(dropEntity, itemId);
 public static bool AllVisibleDropsSkippedNear(World server, Entity player, float2 center, float radius, out bool sawSkipped, out bool sawNonSkipped, HashSet<Entity> ignoreEntities = null)
 {
     sawSkipped = false;
     sawNonSkipped = false;
     if (TestSkipDrop == null || server == null) return false;
     var em = server.EntityManager;
     using (var query = em.CreateEntityQuery(ComponentType.ReadOnly<PickUpItemCD>(), ComponentType.ReadOnly<ContainedObjectsBuffer>(), ComponentType.ReadOnly<Unity.Transforms.LocalTransform>()))
     using (var entities = query.ToEntityArray(Unity.Collections.Allocator.Temp))
     {
         foreach (var e in entities)
         {
             if (ignoreEntities != null && ignoreEntities.Contains(e)) continue;
             var pick = em.GetComponentData<PickUpItemCD>(e);
             if (pick.state == PickUpItemState.HasBeenPickedUp) continue;
             var pos = em.GetComponentData<Unity.Transforms.LocalTransform>(e).Position;
             if (math.distance(pos.xz, center) > radius || !AIVision.CanSee(AIBody.Pos(server, player), pos.xz)) continue;
             var contents = em.GetBuffer<ContainedObjectsBuffer>(e, true);
             if (contents.Length == 0 || contents[0].objectID == ObjectID.None) continue;
             bool pulledToOther = (pick.state == PickUpItemState.IsBeingPickedUp || pick.state == PickUpItemState.ForcePickUp)
                 && pick.targetEntity != Entity.Null && pick.targetEntity != player;
             if (pulledToOther) continue;
             if (TestSkipDrop(e, contents[0].objectID)) sawSkipped = true;
             else sawNonSkipped = true;
         }
     }
     return sawSkipped && !sawNonSkipped;
 }
}
