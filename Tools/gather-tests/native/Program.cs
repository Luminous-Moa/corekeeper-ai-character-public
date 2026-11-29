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
 // 실기 D4 (2026-11-09): a walk step of the actual TunnelSkill ends where the actual GotoSkill starts. Route along y=0 from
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
  Check(t.Start(world,player,0)&&t.Status==SkillStatus.Running&&Logged("walk cut at (20,0)")&&Logged("walk segment to (20,0)")&&AIBrain.Forgot==forgot,"D4: a segment end the walk would refuse is not chosen; the walk goes to the last observed-walkable route tile and the actual GotoSkill starts");
  t=Route(63,0,0);forgot=AIBrain.Forgot;
  Check(!t.Start(world,player,0)&&t.Status==SkillStatus.Failed&&t.Reason.Contains("(1,0)")&&t.Reason.Contains("계획을 버림")&&!t.Reason.Contains("목표 칸의 통행 가능성")&&AIBrain.Forgot==forgot+1,"D4: a plan whose first route tile the walk refuses stops with that fact and drops the cached route, no walk child started");
  t=Route(10,0,10);Check(t.Start(world,player,0)&&t.Status==SkillStatus.Running&&!Logged("walk cut"),"D4: a short open route still walks to the target itself");
  t=Route(40,20,5);Check(t.Start(world,player,0)&&t.Status==SkillStatus.Running&&Logged("walk cut at (5,0)")&&Logged("walk to (5,0) before wall"),"D4: the walk before a wall also stops on the last observed-walkable route tile");
  t=Route(40,4,1);forgot=AIBrain.Forgot;
  Check(!t.Start(world,player,0)&&t.Status==SkillStatus.Failed&&t.Reason.Contains("(2,0)")&&AIBrain.Forgot==forgot+1,"D4: a cut walk that would not move the AI does not mine a wall it has not reached");
  t=Route(40,2,1);AITileReader.Walls[new int2(2,0)]=new AITileReader.Wall{tileset=1};Check(t.Start(world,player,0)&&!Logged("mismatch")&&Logged("mine"),"D4: standing next to the wall still mines it (route open up to it)");
 }
}
