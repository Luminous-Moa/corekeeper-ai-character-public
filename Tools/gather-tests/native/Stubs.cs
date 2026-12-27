using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
namespace Inventory { }
namespace Pug.Properties { }
public enum Tileset { Dirt=1 }
public class AIHandLease { public AIHandLease(World w,Entity p,int slot,bool pick){}public string Check(World w,Entity p,out bool ready){ready=true;return null;} }
public struct EquippedObjectCD { public ContainedObjectsBuffer containedObject; }
public sealed class BigObjectMemory { public bool Has(int x,int y)=>false; public (string name,int x,int y)? At(int x,int y)=>null; }
public sealed class ObjectInfo { public int2 prefabTileSize=new int2(1,1),prefabCornerOffset; public bool centerIsAtEntityPosition,isStackable=true; }
public static class PugDatabase { public static ObjectInfo GetObjectInfo(ObjectID id,int variation=0)=>null; }
public static partial class AIEdge
{
 public static bool AnyPlanActive => PlanActive;
 public static HashSet<int2> ShutDoorsNear(World w,int2 p,int n)=>new HashSet<int2>();
 public static bool StandOk(AITileReader tr,int2 p,HashSet<int2> blocked,HashSet<int2> shut)=>!AITileReader.Walls.ContainsKey(p);
 public static int2 StandTile(World w,float3 p)=>AIBody.TileOf(p);
 public static int2 EnemyTile(World w,float3 p)=>AIBody.TileOf(p);
 public static string WallFact(int2 p)=>"";
 public static void NoteSharedEscape(int2 t,string by,bool refilled,string block=""){}
 public static bool PassDoorTile(int2 p)=>false;
 public static bool IsWalkDoorTile(int2 p)=>false;
 public static List<(ObjectID id,int n)> WallBlocks(World w,Entity p)=>new List<(ObjectID,int)>();
 public static void NotePlaced(World w,ObjectID id,int2 t){}
}
public static class AIObjects
{
 public static readonly HashSet<int2> Blocked=new HashSet<int2>();
 public static readonly HashSet<int2> Critters=new HashSet<int2>();
 public static HashSet<int2> BlockedInView(World w,Entity p,out int ignored){ignored=0;return new HashSet<int2>(Blocked);}
 public static BigObjectMemory BigSeen(Entity p)=>null;
 public static string BlockWhat(Entity p,int2 t,HashSet<int2> inView)=>Critters.Contains(t)?"critter":"object";
 public static bool CritterOnly(Entity p,int2 t)=>Critters.Contains(t);
}
public static partial class AIBody
{
 public static int HeldSlot=0;public static float WalkSpeed=3;
 public static AISkill Current;
 public static int MainEnd(EntityManager em,Entity p,int len)=>len;
 public static int HandSlot(World w,Entity p,bool pick,out string tool,out string swap,bool bareBeforeBroken=false,bool wall=true,int wallReduction=-1,int keep=-1){tool="pick";swap="";return 0;}
 public static bool CanHold(World w,Entity p,bool pick,out int slot,out string reason,bool wall=true,int wallReduction=-1,int keep=-1){slot=0;reason="";return true;}
 public static int ObjectHitSlot(World w,Entity p,out string tool,out string swap,out string beamFact){tool="pick";swap="";beamFact="";return 0;}
 public static bool CanHitObject(World w,Entity p,out int slot,out string reason){slot=0;reason="";return true;}
 public static int WeaponSlotForAttack(World w,Entity p,out string tool,out string swap)=>HandSlot(w,p,false,out tool,out swap);
 public static int ChooseSlot(World w,Entity p,bool pick,out string tool){tool="pick";return 0;}
 public static float2 DirTo(float3 p,float2 t)=>math.normalize(new float2(t.x-p.x,t.y-p.z));
 public static string InventoryDiff(Dictionary<ObjectID,int> a,Dictionary<ObjectID,int> b)=>"변화 없음";
}
public partial class AITileReader
{
 public struct Cell
 {
  public bool HasWall,HasOre,HasRoot,HasImmune,Walkable,HasWater,HasBridge;
  public int OreTileset;
  public PugTilemap.TileCD Wall,Root,Top;
 }
 public static readonly HashSet<int2> Immune=new HashSet<int2>();
 public PugTilemap.TileCD Top(int2 p)=>default;
 public bool Walkable(int2 p)=>!Walls.ContainsKey(p);
 public void Read(int2 p,out Cell c,List<PugTilemap.TileCD> layers=null)
 {
  bool w=HasWall(p,out var wt,out bool hasOre,out int oreTs);
  bool r=Roots.TryGetValue(p,out int rt);
  bool imm=Immune.Contains(p);
  c=new Cell{HasWall=w,HasOre=hasOre,OreTileset=oreTs,HasRoot=r,HasImmune=imm,Walkable=!w,Wall=wt,Root=new PugTilemap.TileCD{tileset=rt,tileType=PugTilemap.TileType.bigRoot},Top=wt};
  if(layers!=null){layers.Clear();if(w)layers.Add(wt);if(r)layers.Add(c.Root);}
 }
}
public static partial class AIWallData
{
 public static int EstimateMiningDamage(World w,Entity p,out int eff){eff=0;return 20;}
 public static int TileEntityHealth(World w,int2 p,int ts=-1)=>10;
 public static int TileEntityHealth(World w,int2 p,PugTilemap.TileType tt)=>10;
 public static string DamageProbe(World w,Entity p,int2 t)=>"controlled game boundary";
 public static string RiskText(World w,ObjectID id)=>"";
 public static bool TryReadLoadedWall(World w,int2 p,out bool loaded,out bool hasWall,out ObjectID wallObj)
 { loaded=true;hasWall=AITileReader.Walls.ContainsKey(p);wallObj=hasWall?ObjectID.WallDirtBlock:ObjectID.None;return true; }
}
public static class AIPlayerSpikeMod {public static string WorldIdNow="test-world";public static List<string> Lines=new List<string>();public static void Log(string s){Lines.Add(s);}public static void LogError(string s,Exception e){} }
public static class AIDigFillDebtBook {public static bool EnsureWorld(string w,float now)=>true;}
public enum AISlot { BreakSkill, RootTimes }
public class AIAgent {public static AIAgent Cur=new AIAgent();public string Id="a";public T Get<T>(AISlot slot) where T:new()=>new T();}
public static class AIDrops {public const int RootSource=1;public static void Note(int source,Dictionary<ObjectID,int> a,Dictionary<ObjectID,int> b){} }
public static class AIDoorPass
{
 public static (float x,float y) SkillMove(float x,float y,Func<bool> can,float fx,float fy)=>(x,y);
 public static bool ReachedOrBeside(HashSet<int2> reach,int x,int y)=>false;
}
public static class AIBaseGuard
{
 public static List<string> EdgeWallsOn(List<(int x,int y)> walls,Func<(int x,int y),string> fact,HashSet<(int x,int y)> known)=>new List<string>();
 public static string DigEdgeStopText(List<string> facts)=>"edge";
 public static string DigEdgeStopShape(List<string> facts)=>"edge";
 public static string TunnelMineProtectedWallStop(bool isProtected,bool isTargetWall,bool allowEdge,bool inEdgeOk)=>null;
 public static string TunnelBreakProtectedRootStop(bool isProtected,bool allowEdge,bool inEdgeOk)=>null;
}
public static class AIPlaceGoal {public static void NoteStop(string s){} }
public static partial class AIBrain {public static int Forgot;public static bool InCombatNow;public static bool GatherMoreArmed;public static void ForgetPlan(int2 p){Forgot++;} }
public static partial class AIGoals
{
 public static void CheckSoon(){}
 public static bool MeasuredStep(AIGoal g)=>false;
 public static bool StepProgress(World w,Entity p,out long a,out long b,out long c,out long prog){a=b=c=prog=0;return false;}
}
public static class AITestSwitches {public static bool Test;}
#if !NATIVE_BOUNDARY
public static class AIOutcomes {public static string Mismatch(string a,bool b,bool c,string d)=>null;public static bool DownText(string s)=>false;}
#endif
// Observed-walkable boundary read by AIFastWalkRunner and TunnelSkill.
public static class AITravel
{
 public const byte MapUnknown=0,MapWalk=1,MapBlocked=2;
 public static HashSet<int2> Walk=new HashSet<int2>();public static int Observed;
 public static void ObserveView(World w,Entity p,bool force=false){Observed++;}
 public static bool KnownWalkable(int2 p)=>Walk.Contains(p);
 public static bool OverGroundAt(AITileReader tr,int2 p)=>false;
 public static byte MapState(int2 p)=>Walk.Contains(p)?MapWalk:MapUnknown;
 public static byte MapWhy(int2 p)=>AIMapWhy.Unknown;
}
public static partial class AIWayLayer
{
 internal readonly struct WalkPolicyResult
 {
  public readonly Func<int2,ObjectID,bool> ClosePlaced;
  public readonly bool FillOn,OpenOwnEdge,StartTrapped;
  public WalkPolicyResult(Func<int2,ObjectID,bool> c,bool f,bool o,bool t){ClosePlaced=c;FillOn=f;OpenOwnEdge=o;StartTrapped=t;}
 }
 public static int WalkPolicyCalls;
 public static bool TestFillOn, TestStartTrapped;
 public static Func<int2,ObjectID,bool> TestPlacedWall;
 internal static WalkPolicyResult WalkPolicy(World w,Entity p,TunnelSkill walk,Func<int2,ObjectID,bool> preClose,bool allowEdge)
 { WalkPolicyCalls++; return new WalkPolicyResult(TestPlacedWall??PlacedWall,TestFillOn,false,TestStartTrapped); }
 public static TrappedVerdict Trapped(World w,Entity p,Func<int2,ObjectID,bool> placedWall=null,bool protectOwnEdge=false)=>TrappedVerdict.NotTrapped();
 public static class Cell { public static HashSet<int2> ReachInViewDoors(AITileReader tr,float3 pos,int2 me,HashSet<int2> ob)=>new HashSet<int2>(); }
 public static class Memory
 {
  public static void NoteTripStop(int2 target,(int x,int y) at,(int x,int y) bestAt,double best,string stop,string key){}
  public static string TripNote(int2 target)=>"";
  public static void NoteFill(string who,int2 at,FillKind k,string why,bool kindOff){}
  public static void Arrived(int2 target){}
 }
}
public static partial class AIWayRules { public static string TrappedWord(TrappedVerdict v)=>""; }
public static class AIMotion { public static int SwingSeq; public static float SwingLeft; }
public static class AIDetonate { public static string MineRail(World w,int2 t,float now)=>null; }
public static class AIRailRead
{
 public static bool SwingOk(World w,Entity p,int2 t,int slot,float now)=>true;
 public static string HeldRecently(Entity p,float now)=>null;
 public static string PeekHeldShape(Entity p,float now)=>null;
 public static string PeekHeldTarget(Entity p,float now)=>null;
}
public static class AIRareKinds { public static bool TellOnly(ObjectID id)=>false; public static bool PickFarm(ObjectID id)=>false; }
public static class AIRareFinds
{
 public static int2 Size(int x,int y)=>new int2(Math.Max(1,x),Math.Max(1,y));
 public static int2 BaseTile(int2 t,int2 sz,int2 cr,bool center)=>t;
 public static void NoteBroken(int2 t,ObjectID id,string by){}
}
public static class AIGrave
{
 public static bool IsOwnGrave(EntityManager em, Entity p, Entity g)=>false;
 public static Dictionary<string,int> LostOf(Entity e,float3 p)=>null;
 public static void GraveGone(Entity e,float3 p,Dictionary<string,int> lost,Dictionary<ObjectID,int> before,float now){}
 public static Dictionary<string,int> RecoveredOf(Dictionary<string,int> lost,Dictionary<ObjectID,int> before,Dictionary<ObjectID,int> after)=>new Dictionary<string,int>();
 public static bool RoomForMissing(World w,Entity p,Dictionary<string,int> lost,Dictionary<string,int> rec)=>true;
 public static void SetWorld(World w){}
 public static void Opened(Entity e,float3 p,Dictionary<string,int> lost,Dictionary<ObjectID,int> before,Dictionary<ObjectID,int> after,string waitWhy,bool full,string tidyEnd,float goneAt){}
 public static void SkillCut(World w,Entity p,Entity e,float3 tp,Dictionary<string,int> lost,Dictionary<ObjectID,int> before,float now,bool tidied,float waitFrom,float riseAt,int recUnits,string tidyEnd,bool down,Dictionary<ObjectID,int> lastAfter,bool noRoom,float goneAt){}
}
public static class AILifeGoalForm { public static string Text(string s)=>string.IsNullOrWhiteSpace(s)?null:s.Trim(); }
public static class AIVitals { public static int Health(World w,Entity p)=>100; public static void NoteMined(World w,int2 t,ObjectID id,float now){} }
public static class AIBaseWalls { public static bool Any=>false; public static readonly HashSet<string> NaturalMadeWalls=new HashSet<string>(); }
public static class AIPlacedWallBook { public static void Note(World w,ObjectID id,int2 t){} public static void NoteFallback(World w,ObjectID id,int2 t){} }
public static class AIPlaceSpot
{
 public static FillKind FillKindOf(AITileReader.Cell c)=>FillKind.None;
 public static bool GroundOrBridge(List<PugTilemap.TileCD> layers)=>false;
}
public static class AIFillCrossGame { public static List<FillItem> Bag(World w,Entity p)=>new List<FillItem>(); }
public sealed class EventRecord { public static EventRecord BaseWorldDigFillDropped(int x,int y,DigFillDropKind k,string detail="")=>new EventRecord(); }
public static class AIPlanner
{
 public static void AddEventRecord(EventRecord e,bool force=false){}
 public static void FindGot(ObjectID id,int2 tile,List<(ObjectID id,int count)> gains,bool fullBag){}
}
public sealed class PlaceSkill : AISkill
{
 public bool FillMode,TileFault,FillCellFault;
 public int Presses;
 public PlaceSkill(ObjectID item,int2 tile,bool a=false,int2? stand=null){}
 public override bool Start(World w,Entity p,float now)=>true;
 public override BodyInput Tick(World w,Entity p,float now)=>Finish(SkillStatus.Done,"placed");
}
public sealed class StepResult { }
public enum MoveHalt { None, Gone, NavFail, DarkEdge, SideNone, SideMany, ArrivedNothing, Lost, DarkWay, Fork, Loop, DeadEnd, Relost }
public static class MoveRunState
{
 public static string HaltWords(MoveHalt h)=>h.ToString();
 public static string ExKeyOf(string kind,string key,int tx,int ty)=>kind=="explore"||kind=="travel_turn"?"exit:"+tx+","+ty:key??"";
 public static string RunExitKey(string runKey)=>null;
}
public enum WalkTargetKind { None = 0, Chest = 1, Maintenance = 2, CookPot = 3, CraftStation = 4 }
public static class AIFieldChoices { public static bool IsCombat(string kind, string key) => kind == "attack" || kind == "flee"; }
public enum CombatFleeCause { None }
public sealed partial class AIWayMemory
{
 internal string _say = "";
 internal object _saySpot;
 public bool LastGate;
 static bool IsFarmTileReason(WayReason w) => false;
 void DropDanger() { }
}
public readonly struct ChestWay
{
 public readonly bool NoWay;
 public readonly long AtUnix;
 public readonly bool HasFrom; public readonly int FromX, FromY;
 public readonly string Why;
 public ChestWay(bool noWay, long atUnix, bool hasFrom, int fromX, int fromY, string why) { NoWay = noWay; AtUnix = atUnix; HasFrom = hasFrom; FromX = fromX; FromY = fromY; Why = why ?? ""; }
}
public partial class TunnelPlan
{
 public Dictionary<int2,(PathBreak kind,Entity e)> breaks=new Dictionary<int2,(PathBreak,Entity)>();
 public List<(int2 p,FillKind kind)> fills=new List<(int2,FillKind)>();
 public int miningEffect,estRestTiles,legTaboo,TotalEst;
 public float planDrift;
 public long gateScore;
 public bool edgeRoute,edgeClosed,walkOnly,noExplosive,partial,sharedSearch,frontRun,noCloser,legTurned,ShutLeg;
 public bool Open => walls.Count == 0 && fills.Count == 0 && breaks.Count == 0;
 public int2 gate;
 public string frontWords="",frontWordsShape="";
 public TunnelPlan RetreatLeg => this;
 public AIWindowLeg.Gate front;
 public AIWindowLeg.Facts frontFacts;
 public bool gateFront;
}
public static class MoveBlindRules { public static int RemainingFillBudget(int maxFills,int filled)=>maxFills<0?-1:Math.Max(0,maxFills-filled); public static bool FillBudgetReached(int maxFills,int filled)=>maxFills>=0&&filled>=maxFills; }
public sealed class BagTidySkill : AISkill { public BagTidySkill(int rev=0){} public override bool Start(World w,Entity p,float now)=>false; public override BodyInput Tick(World w,Entity p,float now)=>BodyInput.Idle; }
public static class AIBodyPlans
{
 public sealed class Ticket { public bool Done=true,Changed,Failed,UnseenBlocked; public TunnelPlan Result; public string Reason="",ReasonShape=""; public int2 Start; }
 public static Ticket Begin(string tag,AITunnel.PlanJob job,int2 start,int2 target,bool combat,int work=1)=>new Ticket{Done=true,Result=job?.Plan,Reason=job?.Why??"",Start=start};
 public static void Cancel(Ticket t){}
}
public enum TrappedKind : byte { No = 0, Yes = 1, Unknown = 2 }
public enum TrappedReason : byte { None = 0, Enclosed = 1, UnseenGround = 2, WindowEdge = 3, Unavailable = 4 }
public readonly struct TrappedVerdict { public readonly TrappedKind Status; public readonly TrappedReason Reason; public readonly int ReachedCells; public bool IsTrapped => Status == TrappedKind.Yes; public bool IsUnknown => Status == TrappedKind.Unknown; public bool HitEdge => Reason == TrappedReason.WindowEdge; public bool Judged => Reason != TrappedReason.None; public TrappedVerdict(TrappedKind s,TrappedReason r,int n=0){Status=s;Reason=r;ReachedCells=n;} public static TrappedVerdict NotTrapped(int n=0)=>new TrappedVerdict(TrappedKind.No,TrappedReason.None,n); }
public static class AIExploreJudge { public const string ExplosiveStopText="폭발 벽 정지"; public static bool RouteRefused(string risk)=>!string.IsNullOrEmpty(risk); }
public static partial class AITunnel
{
 public static int AsyncPlanCalls;
 public sealed class PlanJob { public TunnelPlan Plan; public string Why=""; public bool UnseenBlocked; public TunnelPlan Result => Plan; public void RunUntilDone() {} }
 public static PlanJob BeginBodyPlan(World w,Entity p,float3 at,int2 target,bool allowEdge=false,bool walkOnly=false,bool noExplosive=false,Func<int2,ObjectID,bool> closeWall=null,AILegHint legHint=null,Func<int2,FillKind,bool> banFill=null,int maxFills=-1)
 { AsyncPlanCalls++; return new PlanJob{Plan=Next,Why="controlled route boundary"}; }
}
