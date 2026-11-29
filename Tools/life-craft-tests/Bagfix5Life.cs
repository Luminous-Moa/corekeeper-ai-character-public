// 가방상자 실기 4판 (bagfix3 7b11756e, 2026-11-11, analysis-4.md): the production life page (AILife.Compose → AIInventory
// .LifeEntries / LifeErrands) walked with the production Navigate.
using Unity.Entities;
using Unity.Mathematics;
partial class Program {
 // 결함 2 (3b #112, areas store1): a store goal naming a weapon (the fixture's StorableKind is Wood only, as the game's leaves
 // weapons out) got no leaf at the chest's life step — only one-unit leaves of other kinds, no goal progress.
 static void Bagfix5LifeStoreGoalItemChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,20);bag[1]=Item(ObjectID.CopperSword,1);
  AIBase.Memories.Clear();AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(3,0),openedUnix=1,slots=36,free=30});
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.CopperSword,count=1,where="chest:3,0"};AIGoals.GoalRevision++;
  AILife.LeaveNavigation();var actual=new List<AICandidate>();
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");Step(world,player,actual,"mode","store");
  var page=Step(world,player,actual,"where","chest:3,0");
  var leaves=page.Where(c=>c.life!=null&&c.inventory!=null).ToList();
  var sword=leaves.FirstOrDefault(c=>c.inventory.mode=="errand_store"&&c.itemId==ObjectID.CopperSword);
  Check(sword!=null&&sword.progress&&sword.inventory.count==1,"실기4 결함 2: a store goal naming a weapon gets its store leaf at the chest's life step (goal progress): "+string.Join(" | ",leaves.Select(c=>c.desc)));
  Check(!leaves.Exists(c=>c.itemId!=ObjectID.CopperSword),"실기4 결함 2: the kinds the goal does not name are not listed beside it: "+string.Join(" | ",leaves.Select(c=>c.desc)));
  // an unnamed store goal keeps the storable-kinds rule
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,count=1,where="chest:3,0"};AIGoals.GoalRevision++;AILife.LeaveNavigation();
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");Step(world,player,actual,"mode","store");
  page=Step(world,player,actual,"where","chest:3,0");leaves=page.Where(c=>c.life!=null&&c.inventory!=null).ToList();
  Check(leaves.Count==1&&leaves[0].itemId==ObjectID.Wood,"실기4 결함 2: a store goal naming no item still lists the storable kinds only: "+string.Join(" | ",leaves.Select(c=>c.desc)));
  AILife.LeaveNavigation();AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
 }
 // 결함 6 (3c: chest (-47,13), WallDirtBlock on all eight tiles round it): the production stand tiles of a remembered chest —
 // no walkable tile round it, so the walls round it (sides before corners, nearest first)
 static void Bagfix5WalledStandChecks(){
  var(world,player,bag)=Setup();
  var chest=new AIMemory.Station{id=ObjectID.Chest,tile=new int2(-47,13)};
  AITileReader.Walls=t=>Math.Abs(t.x+47)<=1&&Math.Abs(t.y-13)<=1&&!(t.x==-47&&t.y==13);
  var walk=AICraft.StandTilesFor(world,player,chest);var walls=AICraft.WallTilesFor(world,player,chest);
  Check(walk.Count==0&&walls.Count==8,$"실기4 결함 6: a chest ringed by walls has no walkable stand ({walk.Count}) and eight wall tiles round it ({walls.Count})");
  Check(walls.Count==8&&walls.Take(4).All(t=>t.x==-47||t.y==13)&&walls[0].Equals(new int2(-46,13)),"실기4 결함 6: the footprint's sides come before its corners, nearest to the AI first: "+string.Join(" ",walls.Select(t=>$"({t.x},{t.y})")));
  // the ring one tile out (walled2): the inner tiles are walkable stands, no wall stand is asked
  AITileReader.Walls=t=>Math.Max(Math.Abs(t.x+47),Math.Abs(t.y-13))==2;
  Check(AICraft.StandTilesFor(world,player,chest).Count==8&&AICraft.WallTilesFor(world,player,chest).Count==0,"실기4 결함 6: with the ring one tile out the eight tiles round the chest are walkable stands");
  AITileReader.Walls=null;
 }
 // 실기5 고칠 것 6: the life list's place step marks the chests outside the goal's place too (the same marks as the bag menu)
 static void Bagfix5LifePlaceMarkChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,20);
  AIBase.Memories.Clear();foreach(var x in new[]{3,-3,5})AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(x,0),openedUnix=1,slots=36,free=30});
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.Wood,count=5,where="chest:3,0"};AIGoals.GoalRevision++;
  AILife.LeaveNavigation();var actual=new List<AICandidate>();
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");
  var places=Step(world,player,actual,"mode","store").Where(c=>c.lifeNav?.Op=="where").ToList();
  var goal=places.FirstOrDefault(c=>c.lifeNav.Value=="chest:3,0");var others=places.Where(c=>c.lifeNav.Value!="chest:3,0").ToList();
  Check(goal!=null&&!goal.desc.Contains("목표 장소 밖")&&others.Count==2&&others.All(c=>c.desc.Contains("목표 장소 밖"))&&others.Count(c=>c.desc.Contains("목표 진척에 안 셈"))==1,
   "실기5 고칠 것 6 (나): the life list's place step marks the chests outside the goal's place (the meaning once): "+Navs(places));
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.Wood,count=5,where="area:2,-1,3"};AIGoals.GoalRevision++;AILife.LeaveNavigation();
  AIApproach.Blocked=t=>true;
  Step(world,player,actual,"open","");Step(world,player,actual,"branch","inventory");
  places=Step(world,player,actual,"mode","store").Where(c=>c.lifeNav?.Op=="where").ToList();
  var inside=places.FirstOrDefault(c=>c.lifeNav.Value=="chest:3,0");
  Check(inside!=null&&inside.desc.Contains("목표 구역 안")&&inside.desc.Contains("아는 길 없음"),"실기5 고칠 것 6 (가): under an area goal the area's chest says it is inside and that no way to it is known: "+Navs(places));
  AIApproach.Blocked=null;
  AILife.LeaveNavigation();AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
 }
}
