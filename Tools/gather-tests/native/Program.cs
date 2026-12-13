using System;
using Unity.Entities;
using Unity.Mathematics;
internal static class Program
{
 static int checks;static readonly World world=new World();static readonly Entity player=new Entity{Index=1};
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;Console.WriteLine("PASS "+why);}
 static void Cap(bool on){AIGoals.Goal=new AIGoal{kind=GoalKind.Gather,item=ObjectID.CopperOre,count=10,maxCount=on?10:-1};}
 public static int Main(string[] args)
 {
  var tile=new int2(1,0);AITileReader.Walls[tile]=new AITileReader.Wall{tileset=1,ore=true,oreTileset=4};Cap(true);
  if(Array.IndexOf(args,"--baseline")>=0)
  {
   var old=new MineSkill(tile,false);
   if(!old.Start(world,player,0))throw new Exception("Expected pre-fix bypass did not start");
   old.Tick(world,player,0);
   if(!old.Tick(world,player,1).primary)throw new Exception("Expected pre-fix native primary bypass did not reproduce");
   AITunnel.Next=new TunnelPlan();AITunnel.Next.path.Add(tile);AITunnel.Next.walls.Add((tile,ObjectID.None,1));
   var oldTunnel=new TunnelSkill(new int2(5,0),false,false,"false-progress route");
   if(!oldTunnel.Start(world,player,0))throw new Exception("Expected pre-fix tunnel bypass did not start");
   oldTunnel.Tick(world,player,0);
   if(!oldTunnel.Tick(world,player,1).primary)throw new Exception("Expected pre-fix tunnel primary bypass did not reproduce");
   Console.WriteLine("REPRODUCED pre-fix e1cedcf defect: explicit ceiling still emits actual MineSkill and TunnelSkill native primary input. Offline reproduction only.");return 0;
  }
  var mine=new MineSkill(tile,false);Check(!mine.Start(world,player,0)&&mine.Reason.Contains("실제 벽"),"actual MineSkill.Start blocks unknown native wall yield before hand/navigation inputs");
  Cap(false);mine=new MineSkill(tile,false);Check(mine.Start(world,player,0),"ordinary target leaves native MineSkill start unchanged");
  mine.Tick(world,player,0);Check(mine.Tick(world,player,1).primary,"ordinary goal still produces actual normal mining primary input");
  Cap(true);var input=mine.Tick(world,player,2);Check(!input.primary&&mine.Status==SkillStatus.Failed&&mine.Reason.Contains("MineSkill.Tick"),"ceiling arriving during native swing suppresses next destructive input and reports actual tile");
  AITileReader.Roots[tile]=1;var root=new RootSkill(tile);Check(!root.Start(world,player,0),"actual RootSkill.Start rejects uncertain result under explicit ceiling");
  Cap(false);root=new RootSkill(tile);root.Start(world,player,0);Check(root.Tick(world,player,1).primary,"ordinary target retains native root primary input");
  Cap(true);Check(!root.Tick(world,player,2).primary&&root.Status==SkillStatus.Failed,"actual root input boundary catches newly added ceiling");
  var target=new Entity{Index=7,Version=2};world.EntityManager.Set(target,new HealthCD{health=10});world.EntityManager.Set(target,new ObjectDataCD{objectID=ObjectID.Wood});world.EntityManager.Set(target,new Unity.Transforms.LocalTransform{Position=new float3{x=1}});
  var breaker=new BreakSkill(target);Check(!breaker.Start(world,player,0)&&breaker.Reason.Contains("이외 품목만"),"different source object ID is not accepted as proof of different output");
  Cap(false);breaker=new BreakSkill(target);breaker.Start(world,player,0);Check(breaker.Tick(world,player,1).primary,"ordinary target retains actual native break primary input");
  Cap(true);Check(!breaker.Tick(world,player,2).primary&&breaker.Status==SkillStatus.Failed,"actual break input boundary catches newly added ceiling");
  AITunnel.Next=new TunnelPlan();AITunnel.Next.path.Add(tile);AITunnel.Next.walls.Add((tile,ObjectID.None,1));
  var tunnel=new TunnelSkill(new int2(5,0),false,false,"path");Check(!tunnel.Start(world,player,0)&&tunnel.Reason.Contains("다음 파괴 자식"),"actual TunnelSkill rejects wall child even when route has no resource metadata");
  AITunnel.Next.walls.Clear();AITravel.Walk.Add(tile);var walk=new TunnelSkill(new int2(5,0),false,false,"walk");Check(walk.Start(world,player,0)&&walk.Status==SkillStatus.Running,"confirmed pure walk path is allowed under explicit ceiling");
  AITunnel.Next.walls.Add((tile,ObjectID.None,1));input=walk.Tick(world,player,1);Check(!input.primary&&walk.Status==SkillStatus.Failed&&walk.Reason.Contains("다음 파괴 자식"),"replanned next wall is checked after walking before a new mining child can start");
  Cap(false);tunnel=new TunnelSkill(new int2(5,0),false,false,"path");Check(tunnel.Start(world,player,0),"no explicit ceiling preserves normal tunnel child start");
  D4();
  Console.WriteLine("PASS "+checks+" production native input-boundary checks");return 0;
 }
 // 실기 D4 (2026-11-09): a walk step of the actual TunnelSkill ends where the actual AIFastWalkRunner starts. Route along y=0 from
 // the AI at (0,0); AITravel.Walk is the observed-walkable map both read.
 static TunnelSkill Route(int n,int wallAt,int walkable)
 {
  AITravel.Walk.Clear();AIPlayerSpikeMod.Lines.Clear();AITunnel.Next=new TunnelPlan();
  for(int x=1;x<=n;x++){AITunnel.Next.path.Add(new int2(x,0));if(x<=walkable)AITravel.Walk.Add(new int2(x,0));}
  if(wallAt>0)AITunnel.Next.walls.Add((new int2(wallAt,0),ObjectID.None,1));
  return new TunnelSkill(new int2(n,0),false,false,"remembered chest stand");
 }
 static bool Logged(string s)=>AIPlayerSpikeMod.Lines.Exists(l=>l.Contains(s));
 static void D4()
 {
  Cap(false);AITileReader.Walls.Clear();
  var t=Route(63,0,63);Check(t.Start(world,player,0)&&t.Status==SkillStatus.Running&&Logged("walk segment to (30,0)"),"D4: an open route the walk map holds walks its full 30-tile segment (unchanged)");
  t=Route(63,0,20);int forgot=AIBrain.Forgot;
  Check(t.Start(world,player,0)&&t.Status==SkillStatus.Running&&Logged("walk cut at (20,0)")&&Logged("walk segment to (20,0)")&&AIBrain.Forgot==forgot,"D4: a segment end the walk would refuse is not chosen; the walk goes to the last observed-walkable route tile and the actual AIFastWalkRunner starts");
  t=Route(63,0,0);forgot=AIBrain.Forgot;
  Check(!t.Start(world,player,0)&&t.Status==SkillStatus.Failed&&t.Reason.Contains("(1,0)")&&t.Reason.Contains("계획을 버림")&&!t.Reason.Contains("목표 칸의 통행 가능성")&&AIBrain.Forgot==forgot+1,"D4: a plan whose first route tile the walk refuses stops with that fact and drops the cached route, no walk child started");
  t=Route(10,0,10);Check(t.Start(world,player,0)&&t.Status==SkillStatus.Running&&!Logged("walk cut"),"D4: a short open route still walks to the target itself");
  t=Route(40,20,5);Check(t.Start(world,player,0)&&t.Status==SkillStatus.Running&&Logged("walk cut at (5,0)")&&Logged("walk to (5,0) before wall"),"D4: the walk before a wall also stops on the last observed-walkable route tile");
  t=Route(40,4,1);forgot=AIBrain.Forgot;
  Check(!t.Start(world,player,0)&&t.Status==SkillStatus.Failed&&t.Reason.Contains("(2,0)")&&AIBrain.Forgot==forgot+1,"D4: a cut walk that would not move the AI does not mine a wall it has not reached");
  t=Route(40,2,1);AITileReader.Walls[new int2(2,0)]=new AITileReader.Wall{tileset=1};Check(t.Start(world,player,0)&&!Logged("mismatch")&&Logged("mine"),"D4: standing next to the wall still mines it (route open up to it)");
#if !NATIVE_BASELINE
  Stage3bLiveChecks();
#endif
 }
#if !NATIVE_BASELINE
 sealed class TestWayNow : IWayNow
 {
  public float Now { get; set; } = 100f;
  public long Unix { get; set; } = 1000100;
  public (int x, int y) Body => (0, 0);
  public int Room => 0;
  public bool InRange(int x, int y) => true;
  public byte MapCell(int x, int y) => WayRing.Unseen;
  public byte MapWhy(int x, int y) => AIMapWhy.Unknown;
  public int Tool => 10;
  public long Layer(int x, int y) => 0;
  public int GroundAt(int x, int y) => -1;
  public byte TileState(int x, int y) => 255;
 }
 static (WayReason why, bool noWayEnd, bool wayLost, int count, int liveCount, WalkEnd end) RecordSkillEnd(AIWayMemory mem, TestWayNow me, AISkill s, bool overrideIsWalk = true)
 {
  var e = new WalkEnd
  {
   RunKey = s.Key ?? "",
   ChoiceKey = s.Key ?? "",
   Status = s.Status == SkillStatus.Done ? WalkEndStatus.Done : s.Status == SkillStatus.Failed ? WalkEndStatus.Failed : WalkEndStatus.Cancelled,
   End = s.End,
   Stop = s.Stop,
   StopFacts = s.StopFacts,
   NavFail = s.Walk != null && s.Walk.Owns(s.Reason) ? s.Walk.NavFail : NavFail.None,
   NoWay = s.Walk != null && s.Walk.Owns(s.Reason) ? s.Walk.NoWay : null,
   Reason = s.Reason ?? "",
   FailKey = s.FailKey ?? "",
   FailHead = s.FailHead ?? "",
   At = (0, 0),
   AtKnown = true
  };
  bool isWalk = overrideIsWalk && ((s.Walk != null && s.Walk.Owns(s.Reason)) || s.IsWalkSkill);
  var why = WayNotes.OfEnd(e, isWalk, notWalk: false, blastHeld: false);
  var ev = WayNotes.EndEvidence(e);
  int count = 0;
  if (why != WayReason.None)
  {
   var place = WayNotes.PlaceOfEnd(e, why == WayReason.ActFailed);
   var rec = mem.Note(place, why, WayNotes.Shape(e.FailKey), ev, WayNotes.ActOther, "실패: " + e.Reason, me.Now, me.Unix);
   count = rec?.Count ?? 0;
  }
  bool wayLost = false;
  foreach (var r in mem.Live) if (r.Ev.NoWayEnd) { wayLost = true; break; }
  return (why, ev.NoWayEnd, wayLost, count, mem.Live.Count, e);
 }
 static void ResetWalkStub()
 {
  AIWalkStep.NextStepResult = WalkStatus.Arrived;
  AIWalkStep.NextMove = new float2(1f, 0f);
  AIWalkStep.NextFailCode = SkillEnd.None;
  AIWalkStep.NextFailReason = "";
  AIWalkStep.NextNavFail = NavFail.None;
  AIWalkStep.NextNoWay = null;
  AIObjects.Blocked.Clear();
  AIObjects.Critters.Clear();
  AIWallData.TestReduction = 0;
  AIBody.Position = default;
 }
 static void Stage3bLiveChecks()
 {
  Cap(false);AITileReader.Walls.Clear();AITravel.Walk.Clear();ResetWalkStub();
  var me = new TestWayNow();

  // 1. FastWalk start rejection + actual AIGathering pickup caller on blocked tile + 0 sync/async plan & WalkPolicy calls.
  int pol0=AIWayLayer.WalkPolicyCalls,sync0=AITunnel.SyncPlanCalls,async0=AITunnel.AsyncPlanCalls;
  var blocked=new int2(9,9);
  var fwDeny=TunnelSkill.FastWalk(blocked,"일반 걷기");
  bool denyStarted=fwDeny.Start(world,player,0);
  var mem1=new AIWayMemory();
  var recDeny=RecordSkillEnd(mem1,me,fwDeny);
  var gatherPickupTarget=new AIGatherTarget("pickup","pickup:9,9","CopperOre","구리 광석",blocked,Entity.Null,ObjectID.CopperOre,0,0,false,0,true);
  var gatherPickup=new AIGatherRuntime().Begin(gatherPickupTarget) as TunnelSkill;
  bool gatherPickupStarted=gatherPickup!=null&&gatherPickup.Start(world,player,0);
  var fwAllow=TunnelSkill.FastWalk(blocked,"상자 근접",allowBlockedTarget:true,withNavTail:false);
  bool allowStarted=fwAllow.Start(world,player,0);
  AIWalkStep.NextStepResult=WalkStatus.Moving;AIWalkStep.NextMove=new float2(0.75f,0f);
  var fastIn=fwAllow.Tick(world,player,1);
  fwAllow.Cleanup(world);
  Check(!denyStarted&&fwDeny.Status==SkillStatus.Failed&&!string.IsNullOrEmpty(fwDeny.Reason)&&fwDeny.FailKey==fwDeny.Reason
   &&fwDeny.End==SkillEnd.None&&fwDeny.Stop==WalkStop.None&&fwDeny.StopFacts==null&&fwDeny.Walk==null&&recDeny.end.NavFail==NavFail.None
   &&recDeny.why==WayReason.Failed&&!recDeny.noWayEnd&&recDeny.count==1
   &&gatherPickup!=null&&gatherPickup.IsFastWalk&&!gatherPickupStarted&&gatherPickup.Status==SkillStatus.Failed&&gatherPickup.End==SkillEnd.None&&gatherPickup.Walk==null
   &&allowStarted&&fwAllow.IsFastWalk&&fastIn.move.x>0.5f
   &&AIWayLayer.WalkPolicyCalls==pol0&&AITunnel.SyncPlanCalls==sync0&&AITunnel.AsyncPlanCalls==async0,
   "W3B-4/N5/N6/N7: FastWalk & AIGathering pickup reject blocked tile (7 fields + WayMemory), allowBlockedTarget=true moves, 0 WalkPolicy/SyncPlan/AsyncPlan calls");

  // 2. FastWalk execution NoPath (with nav tail & NoWayFacts) + planned _segWalk NoPath (all 7 fields + WayMemory).
  ResetWalkStub();
  AITravel.Walk.Add(new int2(5,0));
  var nwFast=new NoWayFacts{Start=(0,0),Goal=(5,0),Closest=(2,0)};
  nwFast.Blocks.Add((NoWayBlock.Wall,"WallDirtBlock","보이는 벽",new System.Collections.Generic.List<(int,int)>{(3,0)}));
  var fwFail=TunnelSkill.FastWalk(new int2(5,0),"열린 걷기");
  Check(fwFail.Start(world,player,0),"W3B-N5: FastWalk starts on walkable tile");
  AIWalkStep.NextStepResult=WalkStatus.Failed;AIWalkStep.NextFailCode=SkillEnd.NoPath;AIWalkStep.NextFailReason=nwFast.Reason("길 없음");AIWalkStep.NextNavFail=NavFail.NoWay;AIWalkStep.NextNoWay=nwFast;
  fwFail.Tick(world,player,1);
  var mem2a=new AIWayMemory();
  var recFastNoPath=RecordSkillEnd(mem2a,me,fwFail);
  Check(fwFail.Status==SkillStatus.Failed&&fwFail.Reason.Contains(" (길찾기 mod-astar)")&&fwFail.FailKey.Contains(nwFast.KeyWords)
   &&fwFail.End==SkillEnd.NoPath&&fwFail.Stop==WalkStop.None&&fwFail.StopFacts==null
   &&fwFail.Walk!=null&&fwFail.Walk.Owns(fwFail.Reason)&&recFastNoPath.end.NavFail==NavFail.NoWay
   &&recFastNoPath.why==WayReason.Failed&&recFastNoPath.noWayEnd&&recFastNoPath.wayLost&&recFastNoPath.count==1&&recFastNoPath.liveCount==1,
   "W3B-N5: FastWalk execution NoPath preserves all 7 fields, nav tail, and WayMemory WayLost=true (count=1)");

  ResetWalkStub();
  int planBeforePlanned=AITunnel.SyncPlanCalls+AITunnel.AsyncPlanCalls;
  var tOpen=Route(5,0,5);
  AIWalkStep.NextStepResult=WalkStatus.Moving;AIWalkStep.NextMove=new float2(1f,0f);
  Check(tOpen.Start(world,player,0)&&tOpen.Status==SkillStatus.Running&&(AITunnel.SyncPlanCalls+AITunnel.AsyncPlanCalls)>planBeforePlanned,"W3B-N5/N7: planned open tunnel starts _segWalk and increments plan counter");
  var segIn=tOpen.Tick(world,player,1);
  string prog=tOpen.Progress(world,player);
  Check(segIn.move.x>0.5f&&prog.Contains("지금 단계: 걷기"),
   "W3B-2: planned open tunnel emits real _segWalk Moving input and Progress '지금 단계: 걷기'");
  AIWalkStep.NextStepResult=WalkStatus.Failed;AIWalkStep.NextFailCode=SkillEnd.NoPath;AIWalkStep.NextFailReason=nwFast.Reason("길 없음");AIWalkStep.NextNavFail=NavFail.NoWay;AIWalkStep.NextNoWay=nwFast;
  tOpen.Tick(world,player,2);
  var mem2b=new AIWayMemory();
  var recSegNoPath=RecordSkillEnd(mem2b,me,tOpen);
  Check(tOpen.Status==SkillStatus.Failed&&tOpen.Reason.Contains("(길찾기 mod-astar)")&&tOpen.Reason.Contains("벽 0개 뚫음")
   &&tOpen.FailKey.Contains(nwFast.KeyWords)&&tOpen.End==SkillEnd.NoPath&&tOpen.Stop==WalkStop.None&&tOpen.StopFacts==null
   &&tOpen.Walk!=null&&tOpen.Walk.Owns(tOpen.Reason)&&recSegNoPath.end.NavFail==NavFail.NoWay
   &&recSegNoPath.why==WayReason.Failed&&recSegNoPath.noWayEnd&&recSegNoPath.wayLost&&recSegNoPath.count==1,
   "W3B-N5: planned _segWalk NoPath preserves all 7 fields, nav tail, Summary tail, and WayMemory WayLost=true (count=1)");

  // Before-wall segment Moving carries pickaxe holdSlot.
  ResetWalkStub();
  var tWall=Route(10,5,10);
  AIWalkStep.NextStepResult=WalkStatus.Moving;AIWalkStep.NextMove=new float2(1f,0f);
  Check(tWall.Start(world,player,0)&&tWall.Status==SkillStatus.Running,"W3B-2: before-wall segment starts walking toward the wall");
  var wallSegIn=tWall.Tick(world,player,1);
  Check(wallSegIn.move.x>0.5f&&wallSegIn.slot==0,"W3B-2: before-wall segment emits real Moving input with pickaxe holdSlot");
  tWall.Cleanup(world);

  // 3. Planned TunnelSkill plan==null contract: End=None with non-null Walk, all 7 fields + WayMemory.
  ResetWalkStub();
  AITunnel.Next=null;
  var tNoPlan=new TunnelSkill(new int2(12,0),false,false,"no plan");
  bool noPlanStarted=tNoPlan.Start(world,player,0);
  var mem3=new AIWayMemory();
  var recNoPlan=RecordSkillEnd(mem3,me,tNoPlan);
  Check(!noPlanStarted&&tNoPlan.Status==SkillStatus.Failed&&!string.IsNullOrEmpty(tNoPlan.Reason)&&tNoPlan.FailKey==tNoPlan.Reason
   &&tNoPlan.End==SkillEnd.None&&tNoPlan.Stop==WalkStop.None&&tNoPlan.StopFacts==null
   &&tNoPlan.Walk!=null&&tNoPlan.Walk.Owns(tNoPlan.Reason)&&recNoPlan.end.NavFail==NavFail.None
   &&recNoPlan.why==WayReason.Failed&&!recNoPlan.noWayEnd&&recNoPlan.count==1,
   "W3B-N5: TunnelSkill plan==null preserves all 7 fields (End=None, Walk!=null) and WayMemory Failed (count=1)");

  // 4. Actual MineSkill child creation, execution, and failure (no gather ceiling; real new MineSkill fails in Phase.Equip with tool short).
  ResetWalkStub();
  Cap(false);
  AIWallData.TestReduction=50;
  AITileReader.Walls.Clear();
  AITileReader.Walls[new int2(1,0)]=new AITileReader.Wall{tileset=1};
  AITunnel.Next=new TunnelPlan();AITunnel.Next.path.Add(new int2(1,0));AITunnel.Next.walls.Add((new int2(1,0),ObjectID.WallDirtBlock,3));
  var tMine=new TunnelSkill(new int2(5,0),false,false,"real mine child fail");
  bool mineParentStarted=tMine.Start(world,player,0);
  tMine.Tick(world,player,0); // MineSkill Phase.Approach -> Arrived -> Phase.Equip
  tMine.Tick(world,player,1); // MineSkill Phase.Equip -> est(20) <= reduction(50) -> Failed("도구 부족") -> TunnelSkill.ChildEnded
  var mem4=new AIWayMemory();
  var recMineSelf=RecordSkillEnd(mem4,me,tMine,overrideIsWalk:true);
  var mem4Parent=new AIWayMemory();
  var recMineNonWalk=RecordSkillEnd(mem4Parent,me,tMine,overrideIsWalk:false);
  Check(mineParentStarted&&tMine.Status==SkillStatus.Failed
   &&tMine.Reason.Contains("같은 칸 (1,0)에서 실행 실패: 도구 부족")&&tMine.FailKey==tMine.Reason
   &&tMine.End==SkillEnd.None&&tMine.Stop==WalkStop.None&&tMine.StopFacts==null&&tMine.Walk==null&&recMineSelf.end.NavFail==NavFail.None
   &&recMineSelf.why==WayReason.Failed&&!recMineSelf.noWayEnd&&recMineSelf.count==1
   &&recMineNonWalk.why==WayReason.ActFailed&&!recMineNonWalk.noWayEnd,
   "W3B-N5: actual MineSkill child created & fails on tool short -> TunnelSkill 7 fields (Walk=null, End=None) + WayMemory");

  // 5. CritterRetry retry succeeds -> normal completion (Done).
  ResetWalkStub();
  Cap(false);AITileReader.Walls.Clear();
  var tCritter=Route(5,0,5);
  AIObjects.Blocked.Add(new int2(2,0));
  AIObjects.Critters.Add(new int2(2,0));
  Check(tCritter.Start(world,player,0)&&tCritter.Status==SkillStatus.Running,"W3B-N5: CritterRetry setup starts walk segment");
  AIWalkStep.NextStepResult=WalkStatus.Failed;AIWalkStep.NextFailCode=SkillEnd.NoPath;AIWalkStep.NextFailReason="생물 막힘";AIWalkStep.NextNavFail=NavFail.NoWay;
  tCritter.Tick(world,player,1);
  bool waitingRetry=tCritter.Status==SkillStatus.Running;
  AIObjects.Blocked.Clear();AIObjects.Critters.Clear();
  AIWalkStep.NextStepResult=WalkStatus.Arrived;
  tCritter.Tick(world,player,1f+AICritterWalk.WaitSeconds+0.5f); // retry wait ends -> starts new walk segment
  AIBody.Position=new float3(5f,0f,0f); // body arrives at target
  tCritter.Tick(world,player,1f+AICritterWalk.WaitSeconds+1.0f); // walk segment arrives -> Done
  Check(waitingRetry&&tCritter.Status==SkillStatus.Done,
   "W3B-N5: CritterRetry recovers from critter NoPath and completes with Done");

  // 6a. Down propagation from actual MineSkill child -> End=Down, Walk=null, WayReason.None (0 records).
  ResetWalkStub();
  Cap(false);AITileReader.Walls.Clear();
  AITileReader.Walls[new int2(1,0)]=new AITileReader.Wall{tileset=1};
  AITunnel.Next=new TunnelPlan();AITunnel.Next.path.Add(new int2(1,0));AITunnel.Next.walls.Add((new int2(1,0),ObjectID.WallDirtBlock,1));
  var tDown=new TunnelSkill(new int2(5,0),false,false,"down propagation");
  bool downStarted=tDown.Start(world,player,0);
  AIWalkStep.NextStepResult=WalkStatus.Failed;AIWalkStep.NextFailCode=SkillEnd.Down;AIWalkStep.NextFailReason="AI가 쓰러짐";
  tDown.Tick(world,player,1);
  var mem6a=new AIWayMemory();
  var recDown=RecordSkillEnd(mem6a,me,tDown);
  Check(downStarted&&tDown.Status==SkillStatus.Failed&&tDown.Reason.Contains("AI가 쓰러짐")&&tDown.FailKey==tDown.Reason
   &&tDown.End==SkillEnd.Down&&tDown.Stop==WalkStop.None&&tDown.StopFacts==null&&tDown.Walk==null&&recDown.end.NavFail==NavFail.None
   &&recDown.why==WayReason.None&&recDown.count==0,
   "W3B-N5: Down propagation preserves End=Down, Walk=null, and records 0 entries in WayMemory");

  // 6b. TripStop propagation on far target -> Stop=TripNoCloser, StopFacts!=null, WayReason.Failed (1 record).
  ResetWalkStub();
  Cap(false);AITileReader.Walls.Clear();
  AITunnel.Next=new TunnelPlan{partial=true,noCloser=true,frontWords="막힌 구간"};
  AITunnel.Next.path.Add(new int2(1,0));
  AITravel.Walk.Add(new int2(1,0));
  var tTrip=new TunnelSkill(new int2(100,0),false,false,"far trip stop");
  bool tripStarted=tTrip.Start(world,player,0);
  var mem6b=new AIWayMemory();
  var recTrip=RecordSkillEnd(mem6b,me,tTrip);
  Check(!tripStarted&&tTrip.Status==SkillStatus.Failed&&tTrip.Reason.Contains("더 가까워질 길이 없어 멈춤")&&tTrip.FailKey==tTrip.Reason
   &&tTrip.End==SkillEnd.None&&tTrip.Stop==WalkStop.TripNoCloser&&tTrip.StopFacts!=null&&tTrip.StopFacts.Kind==WalkStop.TripNoCloser
   &&tTrip.Walk==null&&recTrip.end.NavFail==NavFail.None
   &&recTrip.why==WayReason.Failed&&!recTrip.noWayEnd&&recTrip.count==1,
   "W3B-N5: TripStop propagation preserves Stop=TripNoCloser, StopFacts!=null, and WayMemory Failed (count=1)");

  M4WalkOnlyCutRecordsBrokenWallDebtOnce();
  ResetWalkStub();
 }
 // M4 (C1 guard defect): when a MineSkill child has broken a placed base wall while still Running and combat ends so
 // DestApproachWalkOnlyForBody cuts the TunnelSkill on the very next real TunnelSkill.Tick, NoteBrokenMineChild MUST record
 // the tile once before _child cleanup/null so Cleanup->EndOwes->Owe/Defer leaves the fill debt exactly once (and 0 if unbroken).
 static void M4WalkOnlyCutRecordsBrokenWallDebtOnce()
 {
  var prevEnsure = DigFillDebt.OnEnsureWorldFor;
  var prevWorld = AIPlayerSpikeMod.WorldIdNow;
  var wallTile = new int2(1, 0);
  try
  {
   TunnelSkill StartPlacedMineTunnel(string originWorld)
   {
    ResetWalkStub();
    Cap(false);
    AIBrain.DestApproachWalkOnly = false;
    AIBrain.DestApproachWalkOnlyForBody = false;
    AIPlayerSpikeMod.WorldIdNow = originWorld;
    AIWayLayer.TestFillOn = true;
    AIWayLayer.TestStartTrapped = true;
    AIWayLayer.TestPlacedWall = (p, _) => p.Equals(wallTile);
    AITileReader.Walls.Clear();
    AITileReader.Walls[wallTile] = new AITileReader.Wall { tileset = 1 };
    AITunnel.Next = new TunnelPlan();
    AITunnel.Next.path.Add(wallTile);
    AITunnel.Next.walls.Add((wallTile, ObjectID.WallDirtBlock, 1));
    var t = new TunnelSkill(new int2(5, 0), false, false, "m4 combat-return cut");
    if (!t.Start(world, player, 0)) throw new Exception("M4 setup TunnelSkill.Start failed: " + t.Reason);
    t.Tick(world, player, 0); // MineSkill Approach -> Equip
    var swing = t.Tick(world, player, 1); // MineSkill swings (Running)
    if (!swing.primary || t.Status != SkillStatus.Running) throw new Exception("M4 setup MineSkill did not swing while Running");
    return t;
   }

   // Subcase A: direct Owe path (origin world book available) -> exact 1 debt item after real Tick + Cleanup (and idempotent on 2nd Cleanup).
   DigFillDebt.ClearAll();
   DigFillDebt.ClearDeferred();
   DigFillDebt.OnEnsureWorldFor = wId => wId == "world-m4-direct";
   var tDirect = StartPlacedMineTunnel("world-m4-direct");
   AITileReader.Walls.Remove(wallTile); // placed wall broken while MineSkill child is still Running
   AIBrain.DestApproachWalkOnly = true;
   AIBrain.DestApproachWalkOnlyForBody = true;
   tDirect.Tick(world, player, 2);
   bool directCutOk = tDirect.Status == SkillStatus.Failed && tDirect.Reason.Contains("WalkOnly") && tDirect.Reason.Contains("메울 빚");
   tDirect.Cleanup(world);
   int directCount1 = DigFillDebt.Of("a").Items.Count;
   tDirect.Cleanup(world);
   int directCount2 = DigFillDebt.Of("a").Items.Count;
   bool directItemOk = directCount1 == 1 && directCount2 == 1
    && DigFillDebt.Of("a").Items[0].X == wallTile.x && DigFillDebt.Of("a").Items[0].Y == wallTile.y
    && DigFillDebt.Of("a").Items[0].Placed
    && DigFillDebt.DeferredCount == 0;

   // Subcase B: Owe -> Defer path (origin world book unavailable / switched) -> exact 1 deferred item for originWorld, 0 for other world.
   DigFillDebt.ClearAll();
   DigFillDebt.ClearDeferred();
   DigFillDebt.OnEnsureWorldFor = _ => false;
   var tDefer = StartPlacedMineTunnel("world-m4-orig");
   AITileReader.Walls.Remove(wallTile); // placed wall broken while MineSkill child is still Running
   AIBrain.DestApproachWalkOnly = true;
   AIBrain.DestApproachWalkOnlyForBody = true;
   tDefer.Tick(world, player, 2);
   bool deferCutOk = tDefer.Status == SkillStatus.Failed && tDefer.Reason.Contains("WalkOnly");
   tDefer.Cleanup(world);
   int deferCount1 = DigFillDebt.DeferredCount;
   tDefer.Cleanup(world);
   int deferCount2 = DigFillDebt.DeferredCount;
   var wrongWorld = DigFillDebt.TakeDeferredFor("world-other");
   var origWorld = DigFillDebt.TakeDeferredFor("world-m4-orig");
   bool deferItemOk = deferCount1 == 1 && deferCount2 == 1
    && wrongWorld.Count == 0 && origWorld.Count == 1
    && origWorld[0].X == wallTile.x && origWorld[0].Y == wallTile.y
    && origWorld[0].OriginWorld == "world-m4-orig" && origWorld[0].Placed
    && DigFillDebt.Of("a").Items.Count == 0 && DigFillDebt.DeferredCount == 0;

   // Subcase C (control): wall still standing when WalkOnlyForBody cuts MineSkill -> 0 debt and 0 deferred items.
   DigFillDebt.ClearAll();
   DigFillDebt.ClearDeferred();
   DigFillDebt.OnEnsureWorldFor = _ => true;
   var tControl = StartPlacedMineTunnel("world-m4-ctrl");
   // wallTile intentionally NOT removed from AITileReader.Walls
   AIBrain.DestApproachWalkOnly = true;
   AIBrain.DestApproachWalkOnlyForBody = true;
   tControl.Tick(world, player, 2);
   tControl.Cleanup(world);
   bool controlOk = tControl.Status == SkillStatus.Failed
    && DigFillDebt.Of("a").Items.Count == 0 && DigFillDebt.DeferredCount == 0;

   Check(directCutOk && directItemOk && deferCutOk && deferItemOk && controlOk,
    $"W5a-M4: real TunnelSkill.Tick WalkOnlyForBody cut records broken placed-wall debt exactly once (direct={directCutOk && directItemOk} defer={deferCutOk && deferItemOk} controlUnbroken={controlOk})");
  }
  finally
  {
   AIBrain.DestApproachWalkOnly = false;
   AIBrain.DestApproachWalkOnlyForBody = false;
   AIWayLayer.TestFillOn = false;
   AIWayLayer.TestStartTrapped = false;
   AIWayLayer.TestPlacedWall = null;
   AIPlayerSpikeMod.WorldIdNow = prevWorld;
   DigFillDebt.ClearAll();
   DigFillDebt.ClearDeferred();
   DigFillDebt.OnEnsureWorldFor = prevEnsure;
  }
 }
#endif
}
