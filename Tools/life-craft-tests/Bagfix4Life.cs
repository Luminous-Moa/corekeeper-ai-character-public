// 가방상자 실기 3판 (bagfix3 11e30587, 2026-11-11, analysis-3.md): the production storage errands (AIInventory.LifeErrands) bound to
// the goal (AILife.ForGoal / Resolve) and the production result path (AILife.Starting / Ended / TakeExecutionFailures).
using Unity.Entities;
using Unity.Mathematics;
partial class Program {
 // 결함 1 (3b #531-#540, 3c): 52 remembered chests split into areas; the store goal named chest:-39,4.
 static List<AICandidate> Bagfix4Chests(World world,Entity player,int2 goalChest){
  AIBase.Memories.Clear();
  for(int x=-64;x<-33;x+=3)for(int y=0;y<12;y+=3)if(x!=goalChest.x||y!=goalChest.y)AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(x,y),openedUnix=1,slots=36,free=30});
  for(int x=-30;x<-20;x+=2)AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(x,2),openedUnix=1,slots=36,free=30});
  AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=goalChest,openedUnix=1,slots=36,free=30});
  return new List<AICandidate>();
 }
 // The errands of one remembered chest for the current goal's selection, the place set to that chest.
 static List<AICandidate> ErrandsAt(World world,Entity player,AIBase.ChestMem memory,out string noWay){
  var sel=AILife.ForGoal(AIGoals.Goal);sel.Where=$"chest:{memory.tile.x},{memory.tile.y}";
  return AIInventory.LifeErrands(world,player,AIObservation.Take(world,player,false),"",sel,memory,out noWay);
 }
 static AIBase.ChestMem MemoryAt(int2 tile)=>AIBase.Memories.Single(m=>m.tile.Equals(tile));
 static void Bagfix4LifeChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,20);
  var goalTile=new int2(-39,4);Bagfix4Chests(world,player,goalTile);
  var goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.Wood,count=10,where="chest:-39,4"};AIGoals.Goal=goal;AIGoals.GoalRevision++;
  var at=ErrandsAt(world,player,MemoryAt(goalTile),out _);
  var store=at.FirstOrDefault(c=>c.inventory!=null&&c.inventory.mode=="errand_store");
  Check(store!=null&&store.progress&&store.life.MatchesGoal&&store.life.Where=="chest:-39,4"&&store.inventory.count==10,
   "실기3 결함 1: among 52 chests the goal's chest gives the store errand of the goal's 10 Wood, bound to the goal: "+string.Join(" | ",at.Select(c=>c.desc)));
  var other=ErrandsAt(world,player,MemoryAt(new int2(-64,0)),out _);
  Check(other.Count>0&&other.TrueForAll(c=>!c.progress&&!c.life.MatchesGoal),"실기3 결함 1: another chest's errand is a separate action (no goal progress)");
  AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
 }
}
// 결함 4: a life execution that fails at once (a fake skill: the life result path is what is checked)
sealed class Bagfix4FailSkill:AISkill,ILifeResult{
 public int Work;public int ConfirmedWork=>Work;public int ConfirmedReceived=>0;public int RequestedWork=>1;public string ResultStage=>"fixture";
 public override bool Start(World w,Entity p,float now)=>true;public override BodyInput Tick(World w,Entity p,float now)=>BodyInput.Idle;
}
partial class Program {
 // 결함 4 (3b #542 t1586.6, S8c t1765.7: 173 times): a take errand to a chest with no known way was an execution choice and
 // failed in 0.0 s, and the same choice came back.
 static void Bagfix4NoWayChecks(){
  var(world,player,bag)=Setup();
  AIBase.Memories.Clear();var mem=new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(-32,-1),openedUnix=1,slots=36,free=30};mem.items[ObjectID.Wood]=4;AIBase.Memories.Add(mem);
  AIGoals.Goal=new AIGoal{kind=GoalKind.Take,item=ObjectID.Wood,count=2,where="chest:-32,-1"};AIGoals.GoalRevision++;
  AIApproach.Blocked=t=>true;
  var rows=ErrandsAt(world,player,mem,out string noWay);
  Check(rows.Count==0&&noWay!=null&&noWay.Contains("아는 길 없음"),"실기3 결함 4: a chest with no known way gives no errand, only the fact: "+noWay);
  AIApproach.Blocked=null;
  rows=ErrandsAt(world,player,mem,out noWay);
  var leaf=rows.FirstOrDefault(c=>c.life!=null&&c.inventory!=null&&c.inventory.mode=="errand_take");
  Check(leaf!=null&&noWay==null&&leaf.life.MatchesGoal&&leaf.inventory.count==2,"실기3 결함 4: with a known way the take errand of the goal's 2 Wood is offered");
  if(leaf==null)return;
  var skill=new Bagfix4FailSkill{Name="가방 조작",Key=leaf.key,Run=1};AILife.Starting(leaf,skill);
  skill.Status=SkillStatus.Failed;skill.Reason="기억한 상자 chest:-32,-1로 가는 아는 길 없음: fixture";AILife.Ended(skill);
  Check(AILife.TakeExecutionFailures().Count==0&&AILife.PeekUpperObs().ResultRun==1,"실기3 결함 4: one failure is the result only, no report");
  skill=new Bagfix4FailSkill{Name="가방 조작",Key=leaf.key,Run=2};AILife.Starting(leaf,skill);
  skill.Status=SkillStatus.Failed;skill.Reason="기억한 상자 chest:-32,-1로 가는 아는 길 없음: fixture";AILife.Ended(skill);
  var reports=AILife.TakeExecutionFailures();string report=reports.Count==1?AILifeWords.RepeatFailureText(reports[0]):null;
  Check(report!=null&&reports[0].SkillName=="가방 조작"&&reports[0].Branch=="inventory"&&reports[0].Mode=="take"&&reports[0].Repeats==2&&reports[0].GoalRev==AIGoals.GoalRevision&&reports[0].Run==2&&AILife.TakeExecutionFailures().Count==0&&report.Contains("2번")&&report.Contains("아는 길 없음"),"실기3 결함 4: the same execution failing for the same reason twice in a row is queued once for the second execution: "+report);
  AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
 }
}
