// 가방상자 실기3 검수 2 (review-2.md, 2026-11-11): the life page follow-up fixes, on the production AILife / AIInventory.
using Unity.Entities;
using Unity.Mathematics;
partial class Program {
 // 검수 2 고칠 것 1: 50 chests, a store goal naming no chest. 'back' went to the top of the place step, so seeing another chest of
 // the same small area walked down two seen areas again — counted, and the list closed after 3 chests. Now back goes to the
 // parent area: six and more chests can be looked at.
 static void Bagfix4LifeBackChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,20);
  Bagfix4Chests(world,player,new int2(-39,4));
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.Wood,count=10};AIGoals.GoalRevision++;
  AILife.LeaveNavigation();AIPlayerSpikeMod.Logs.Clear();var actual=new List<AICandidate>();
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");Step(world,player,actual,"mode","store");
  var targets=AIBase.Memories.Where(m=>m.tile.x>=-64&&m.tile.x<-56&&m.tile.y>=0&&m.tile.y<8).Select(m=>$"chest:{m.tile.x},{m.tile.y}").ToList();
  int seen=0;
  foreach(var target in targets){
   var t=AIChestAreas.GoalChest(target,out var tile);
   for(int guard=0;guard<6&&AILife.Cursor.Open&&AILife.Cursor.Where!=target;guard++){
    UnityEngine.Time.realtimeSinceStartup+=1f;
    var page=AILife.Compose(world,player,AIObservation.Take(world,player,false),"",false,new List<AICandidate>(actual));
    var nav=page.FirstOrDefault(c=>c.lifeNav?.Op=="where"&&c.lifeNav.Value==target)??page.FirstOrDefault(c=>c.lifeNav?.Op=="where"&&AIChestAreas.Holds(c.lifeNav.Value,tile));
    if(nav==null)break;AILife.Navigate(nav.lifeNav);
   }
   if(!AILife.Cursor.Open||AILife.Cursor.Where!=target)break;
   seen++;
   var at=AILife.Compose(world,player,AIObservation.Take(world,player,false),"",false,new List<AICandidate>(actual));
   AILife.Navigate(at.First(c=>c.lifeNav?.Op=="back").lifeNav);
  }
  Check(seen>=6&&AILife.Cursor.Open,$"검수2 1: in a small area of 50 chests the life list lets the model look at {seen} different chests one after another (back goes to the parent area) — "+string.Join(" / ",AIPlayerSpikeMod.Logs));
  Check(AILife.Cursor.Open&&AIChestAreas.IsArea(AILife.Cursor.Where),"검수2 1: back from a chest stays in its area ("+AILife.Cursor.Where+")");
  AILife.LeaveNavigation();AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;UnityEngine.Time.realtimeSinceStartup=0;
 }
 // 검수 2 작은 것 4·5: the life list closes after a failure only when the run did no work; a close by the program is no empty look
 // of the model; the model is told the program closed it
 static void Bagfix4LifeCloseChecks(){
  var(world,player,bag)=Setup();
  AIBase.Memories.Clear();var mem=new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(3,0),openedUnix=1,slots=36,free=30};mem.items[ObjectID.Wood]=4;AIBase.Memories.Add(mem);
  AIGoals.Goal=new AIGoal{kind=GoalKind.Take,item=ObjectID.Wood,count=2,where="chest:3,0"};AIGoals.GoalRevision++;
  AILife.LeaveNavigation();var actual=new List<AICandidate>();
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");Step(world,player,actual,"mode","take");
  var page=Step(world,player,actual,"where","chest:3,0");
  var leaf=page.First(c=>c.life!=null&&c.inventory!=null);
  // a failure after some work: the list stays where it was
  var skill=new Bagfix4FailSkill{Name="가방 조작",Key=leaf.key,Run=1,Work=1};AILife.Starting(leaf,skill);
  skill.Status=SkillStatus.Failed;skill.Reason="fixture: 도중 실패";AILife.Ended(skill);
  Check(AILife.Cursor.Open&&AILife.Cursor.Where=="chest:3,0","검수2 4: a failure after some work keeps the life list at its step");
  // the model closed and opened the list again while the run went on; the run then fails with no work: the program closes it,
  // and that close is no empty look of the model (the open entry says no '고른 것 없이 닫음')
  UnityEngine.Time.realtimeSinceStartup+=1f;
  skill=new Bagfix4FailSkill{Name="가방 조작",Key=leaf.key,Run=2};AILife.Starting(leaf,skill);
  Step(world,player,actual,"close","");UnityEngine.Time.realtimeSinceStartup+=1f;Step(world,player,actual,"open","");
  skill.Status=SkillStatus.Failed;skill.Reason="fixture: 시작 실패";AILife.Ended(skill);
  Check(!AILife.Cursor.Open,"검수2 4: a failure with no work closes the life list");
  Check(AILife.Report().Contains("프로그램이 생활 목록을 닫음"),"검수2 5: the model is told the program closed the list: "+AILife.Report());
  UnityEngine.Time.realtimeSinceStartup+=1f;
  var closed=AILife.Compose(world,player,AIObservation.Take(world,player,false),"",false,new List<AICandidate>(actual));
  var open=closed.FirstOrDefault(c=>c.lifeNav?.Op=="open");
  Check(open!=null&&!open.desc.Contains("고른 것 없이 닫음"),"검수2 4: the program's close is not the model's empty look: "+open?.desc);
  AILife.LeaveNavigation();AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;UnityEngine.Time.realtimeSinceStartup=0;
 }
}
