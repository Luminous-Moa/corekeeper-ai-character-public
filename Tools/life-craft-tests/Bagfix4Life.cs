// 가방상자 실기 3판 (bagfix3 11e30587, 2026-11-11, analysis-3.md): the production life page (AILife.Compose → AIInventory
// .LifeEntries) walked with the production Navigate.
using Unity.Entities;
using Unity.Mathematics;
partial class Program {
 // 결함 1 (3b #531-#540, 3c): 52 remembered chests split into areas; the store goal named chest:-39,4 but no area step said
 // which area held it (AILife.Matches compared the where text only, so GoalFit never spoke on an area).
 static List<AICandidate> Bagfix4Chests(World world,Entity player,int2 goalChest){
  AIBase.Memories.Clear();
  for(int x=-64;x<-33;x+=3)for(int y=0;y<12;y+=3)if(x!=goalChest.x||y!=goalChest.y)AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(x,y),openedUnix=1,slots=36,free=30});
  for(int x=-30;x<-20;x+=2)AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(x,2),openedUnix=1,slots=36,free=30});
  AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=goalChest,openedUnix=1,slots=36,free=30});
  return new List<AICandidate>();
 }
 static string Navs(List<AICandidate> page)=>string.Join(" | ",page.Where(c=>c.lifeNav!=null).Select(c=>c.lifeNav.Op+":"+c.lifeNav.Value+" "+c.desc));
 static void Bagfix4LifeChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,20);
  var goalTile=new int2(-39,4);var actual=Bagfix4Chests(world,player,goalTile);
  var goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.Wood,count=10,where="chest:-39,4"};AIGoals.Goal=goal;AIGoals.GoalRevision++;
  AILife.LeaveNavigation();
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");
  var areas=Step(world,player,actual,"mode","store");
  var whereNavs=areas.Where(c=>c.lifeNav?.Op=="where").ToList();
  var holding=whereNavs.FirstOrDefault(c=>c.lifeNav.Value=="area:-64,0,32");
  Check(holding!=null&&holding.desc.Contains("현재 목표 상자 chest:-39,4 있음")&&holding.desc.Contains("에 맞는 선택"),
   "실기3 결함 1: the area step that holds the goal's chest says so (현재 목표 상자) and fits the goal: "+Navs(areas));
  Check(whereNavs.Count>0&&whereNavs[0].lifeNav.Value=="chest:-39,4"&&whereNavs[0].desc.Contains("현재 목표 상자"),
   "실기3 결함 1: the goal's chest is the first place of the area step (no area to walk through): "+Navs(areas));
  var other=whereNavs.FirstOrDefault(c=>c.lifeNav.Value=="area:-32,0,32");
  Check(other!=null&&!other.desc.Contains("현재 목표 상자")&&!other.desc.Contains("맞는 선택"),"실기3 결함 1: an area without the goal's chest is not marked: "+other?.desc);
  var inner=Step(world,player,actual,"where","area:-64,0,32");
  var innerWhere=inner.Where(c=>c.lifeNav?.Op=="where").ToList();
  Check(innerWhere.Count>0&&innerWhere[0].lifeNav.Value=="chest:-39,4"||innerWhere.Count>0&&innerWhere[0].lifeNav.Value.StartsWith("area:")&&innerWhere[0].desc.Contains("현재 목표 상자 chest:-39,4 있음"),
   "실기3 결함 1: inside the area the goal's chest (or its smaller area) comes first and is marked: "+Navs(inner));
  AILife.LeaveNavigation();AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
 }
}
partial class Program {
 // 결함 2 (E5 '착용 장비 → 뒤로', the life list walked inside without a leaf): the life list counts its inside navigations
 // as the gather / move list does (ListBrowseMemory.Navigated) and closes after MaxNavsWithoutLeaf without a leaf.
 static void Bagfix4LifeNavChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,20);
  AIBase.Memories.Clear();AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(3,0),openedUnix=1,slots=36,free=30});
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.Wood,count=10,where="chest:3,0"};AIGoals.GoalRevision++;
  AILife.LeaveNavigation();AIPlayerSpikeMod.Logs.Clear();var actual=new List<AICandidate>();
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");
  int cycles=0;
  for(;cycles<12&&AILife.Cursor.Open;cycles++){
   UnityEngine.Time.realtimeSinceStartup+=1f;
   var page=AILife.Compose(world,player,AIObservation.Take(world,player,false),"",false,new List<AICandidate>(actual));
   var mode=page.FirstOrDefault(c=>c.lifeNav?.Op=="mode"&&c.lifeNav.Value=="store");if(mode==null)break;
   AILife.Navigate(mode.lifeNav);if(!AILife.Cursor.Open)break;
   page=AILife.Compose(world,player,AIObservation.Take(world,player,false),"",false,new List<AICandidate>(actual));
   AILife.Navigate(page.First(c=>c.lifeNav?.Op=="back").lifeNav);
  }
  Check(!AILife.Cursor.Open&&cycles<=ListBrowseMemory.MaxNavsWithoutLeaf+1&&AIPlayerSpikeMod.Logs.Exists(l=>l.Contains("navigations without choosing a leaf")),
   $"실기3 결함 2: the life list walked back and forth without a leaf is closed (after {cycles} cycles): "+string.Join(" / ",AIPlayerSpikeMod.Logs));
  AILife.LeaveNavigation();AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;UnityEngine.Time.realtimeSinceStartup=0;
 }
}
// 결함 4: a life execution that fails at once (a fake skill: the life list's own state is what is checked)
sealed class Bagfix4FailSkill:AISkill,ILifeResult{
 public int Work;public int ConfirmedWork=>Work;public int ConfirmedReceived=>0;public int RequestedWork=>1;public string ResultStage=>"fixture";
 public override bool Start(World w,Entity p,float now)=>true;public override BodyInput Tick(World w,Entity p,float now)=>BodyInput.Idle;
}
partial class Program {
 // 결함 4 (3b #542 t1586.6, S8c t1765.7: 173 times): a take errand to a chest with no known way was an execution choice and
 // failed in 0.0 s; the life list stayed open at that step (TreeOnly left request_plan out) and offered the same leaf again.
 static void Bagfix4NoWayChecks(){
  var(world,player,bag)=Setup();
  AIBase.Memories.Clear();var mem=new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(-32,-1),openedUnix=1,slots=36,free=30};mem.items[ObjectID.Wood]=4;AIBase.Memories.Add(mem);
  AIGoals.Goal=new AIGoal{kind=GoalKind.Take,item=ObjectID.Wood,count=2,where="chest:-32,-1"};AIGoals.GoalRevision++;
  AILife.LeaveNavigation();var actual=new List<AICandidate>();
  AIApproach.Blocked=t=>true;
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");Step(world,player,actual,"mode","take");
  var page=Step(world,player,actual,"where","chest:-32,-1");
  Check(!page.Exists(c=>c.life!=null&&c.inventory!=null)&&AILife.Report().Contains("아는 길 없음")&&AILife.Report().Contains("실행 선택지 없음"),
   "실기3 결함 4: a chest with no known way gives no errand leaf at its life step, only the fact: "+AILife.Report()+" | "+string.Join(" | ",page.Select(c=>c.kind+":"+c.key)));
  AIApproach.Blocked=null;
  page=AILife.Compose(world,player,AIObservation.Take(world,player,false),"",false,new List<AICandidate>(actual));
  var leaf=page.FirstOrDefault(c=>c.life!=null&&c.inventory!=null&&c.inventory.mode=="errand_take");
  Check(leaf!=null,"실기3 결함 4: with a known way the errand leaf is offered as before");
  if(leaf==null)return;
  // the leaf ran and failed at once (the way was lost meanwhile): the list closes, so the next decision has request_plan back
  var skill=new Bagfix4FailSkill{Name="가방 조작",Key=leaf.key,Run=1};AILife.Starting(leaf,skill);
  skill.Status=SkillStatus.Failed;skill.Reason="기억한 상자 chest:-32,-1로 가는 아는 길 없음: fixture";AILife.Ended(skill);
  Check(!AILife.Cursor.Open,"실기3 결함 4: a life execution that failed closes the life list (the same leaf is not left one choice away; request_plan comes back)");
  Check(AILife.TakeStallReports().Count==0,"실기3 결함 4: one failure is no report");
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");Step(world,player,actual,"mode","take");Step(world,player,actual,"where","chest:-32,-1");
  page=AILife.Compose(world,player,AIObservation.Take(world,player,false),"",false,new List<AICandidate>(actual));
  leaf=page.First(c=>c.life!=null&&c.inventory!=null&&c.inventory.mode=="errand_take");
  skill=new Bagfix4FailSkill{Name="가방 조작",Key=leaf.key,Run=2};AILife.Starting(leaf,skill);
  skill.Status=SkillStatus.Failed;skill.Reason="기억한 상자 chest:-32,-1로 가는 아는 길 없음: fixture";AILife.Ended(skill);
  var reports=AILife.TakeStallReports();string report=reports.Count==1?reports[0]:null;
  Check(report!=null&&report.Contains("2번")&&report.Contains("아는 길 없음"),"실기3 결함 4: the same execution failing for the same reason twice in a row is reported to the upper LLM (action_replan): "+report);
  AILife.LeaveNavigation();AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
 }
}
