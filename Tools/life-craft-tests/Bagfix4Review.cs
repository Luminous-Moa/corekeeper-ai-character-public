// 가방상자 실기3 검수 2 (review-2.md, 2026-11-11): the life result follow-up, on the production AILife / AIInventory.
using Unity.Entities;
using Unity.Mathematics;
partial class Program {
 // 검수 2 작은 것 4: a failure after some work keeps that work as the goal's; a failure with no work is a failure of its own run
 // (two different reasons in a row are no repeat)
 static void Bagfix4LifeCloseChecks(){
  var(world,player,bag)=Setup();
  AIBase.Memories.Clear();var mem=new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(3,0),openedUnix=1,slots=36,free=30};mem.items[ObjectID.Wood]=4;AIBase.Memories.Add(mem);
  AIGoals.Goal=new AIGoal{kind=GoalKind.Take,item=ObjectID.Wood,count=2,where="chest:3,0"};AIGoals.GoalRevision++;
  var leaf=ErrandsAt(world,player,mem,out _).First(c=>c.life!=null&&c.inventory!=null);
  var skill=new Bagfix4FailSkill{Name="가방 조작",Key=leaf.key,Run=1,Work=1};AILife.Starting(leaf,skill);
  skill.Status=SkillStatus.Failed;skill.Reason="fixture: 도중 실패";AILife.Ended(skill);
  var first=AILife.PeekUpperObs();
  Check(first.ResultRun==1&&first.Result!=null&&first.Result.Work==1&&first.Result.MatchesGoal,
   "검수2 4: a failure after some work keeps its confirmed work in the goal's result");
  skill=new Bagfix4FailSkill{Name="가방 조작",Key=leaf.key,Run=2};AILife.Starting(leaf,skill);
  skill.Status=SkillStatus.Failed;skill.Reason="fixture: 시작 실패";AILife.Ended(skill);
  var second=AILife.PeekUpperObs();
  Check(second.ResultRun==2&&second.Result.Work==0&&second.Result.Outcome==LifeResultOutcome.AllFailed&&AILife.TakeExecutionFailures().Count==0,
   "검수2 4: the next run failing with no work is its own failed result; a different reason is no repeat report");
  AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
 }
}
