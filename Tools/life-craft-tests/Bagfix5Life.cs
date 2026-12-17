// 가방상자 실기 4판 (bagfix3 7b11756e, 2026-11-11, analysis-4.md): the production storage errands (AIInventory.LifeErrands)
// bound to the goal (AILife.ForGoal / Resolve).
using Unity.Entities;
using Unity.Mathematics;
partial class Program {
 // 결함 2 (3b #112, areas store1): a store goal naming a weapon (the fixture's StorableKind is Wood only, as the game's leaves
 // weapons out) got no errand at its chest — only one-unit errands of other kinds, no goal progress.
 static void Bagfix5LifeStoreGoalItemChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,20);bag[1]=Item(ObjectID.CopperSword,1);
  AIBase.Memories.Clear();AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(3,0),openedUnix=1,slots=36,free=30});
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.CopperSword,count=1,where="chest:3,0"};AIGoals.GoalRevision++;
  var leaves=ErrandsAt(world,player,MemoryAt(new int2(3,0)),out _).Where(c=>c.life!=null&&c.inventory!=null).ToList();
  var sword=leaves.FirstOrDefault(c=>c.inventory.mode=="errand_store"&&c.itemId==ObjectID.CopperSword);
  Check(sword!=null&&sword.progress&&sword.inventory.count==1,"실기4 결함 2: a store goal naming a weapon gets its store errand at its chest (goal progress): "+string.Join(" | ",leaves.Select(c=>c.key)));
  Check(!leaves.Exists(c=>c.itemId!=ObjectID.CopperSword),"실기4 결함 2: the kinds the goal does not name are not listed beside it: "+string.Join(" | ",leaves.Select(c=>c.key)));
  // an unnamed store goal keeps the storable-kinds rule
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,count=1,where="chest:3,0"};AIGoals.GoalRevision++;
  leaves=ErrandsAt(world,player,MemoryAt(new int2(3,0)),out _).Where(c=>c.life!=null&&c.inventory!=null).ToList();
  Check(leaves.Count==1&&leaves[0].itemId==ObjectID.Wood,"실기4 결함 2: a store goal naming no item still lists the storable kinds only: "+string.Join(" | ",leaves.Select(c=>c.key)));
  AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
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
  // diagonal-only corner next to blocked cardinals (e.g. Furnace + bigRoot): StandTilesFor keeps the corner, DirectWalkStandsFor rejects it
  var pot=new AIMemory.Station{id=ObjectID.Chest,tile=new int2(7,-7)};
  AITileReader.Walls=t=>(t.x==7&&t.y==-8)||(t.x==8&&t.y==-7)||(t.x==8&&t.y==-8)||(t.x>=6&&t.x<=8&&t.y==-6);
  AIObjects.TestBlocked=new System.Collections.Generic.HashSet<int2>{new int2(6,-7)};
  var rawStands=AICraft.StandTilesFor(world,player,pot);
  var directStands=AICraft.DirectWalkStandsFor(world,player,ObjectID.Chest,pot.tile,AICraft.StationRange);
  Check(rawStands.Contains(new int2(6,-8))&&directStands.Count==0,$"direct walk stands exclude object-blocked and corner-pinched diagonal tiles (raw={rawStands.Count} direct={directStands.Count})");
  // opening one cardinal side admits it as a direct walk stand
  AITileReader.Walls=t=>(t.x==8&&t.y==-7)||(t.x==8&&t.y==-8)||(t.x>=6&&t.x<=8&&t.y==-6);
  var openDirect=AICraft.DirectWalkStandsFor(world,player,ObjectID.Chest,pot.tile,AICraft.StationRange);
  Check(openDirect.Contains(new int2(7,-8))&&!openDirect.Contains(new int2(6,-7))&&!openDirect.Contains(new int2(6,-8)),$"direct walk stands include open cardinal tile and still exclude object-blocked and half-pinched corner (open={openDirect.Count})");
  AIObjects.TestBlocked=null;
  AITileReader.Walls=null;
 }
 // 실기5 고칠 것 6: under a store goal naming a place, a chest outside it is a separate action (no goal progress); under an area
 // goal the area's chest is the goal's, and a chest of the area with no known way gives no errand, only the fact
 static void Bagfix5LifePlaceMarkChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,20);
  AIBase.Memories.Clear();foreach(var x in new[]{3,-3,5})AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(x,0),openedUnix=1,slots=36,free=30});
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.Wood,count=5,where="chest:3,0"};AIGoals.GoalRevision++;
  var goal=ErrandsAt(world,player,MemoryAt(new int2(3,0)),out _);var outside=ErrandsAt(world,player,MemoryAt(new int2(-3,0)),out _);
  Check(goal.Count>0&&goal.TrueForAll(c=>c.progress&&c.life.MatchesGoal)&&outside.Count>0&&outside.TrueForAll(c=>!c.progress&&!c.life.MatchesGoal),
   "실기5 고칠 것 6 (나): the goal's chest gives goal progress; a chest outside the goal's place is a separate action");
  AIGoals.Goal=new AIGoal{kind=GoalKind.Store,item=ObjectID.Wood,count=5,where="area:2,-1,3"};AIGoals.GoalRevision++;
  var inside=ErrandsAt(world,player,MemoryAt(new int2(3,0)),out _);var away=ErrandsAt(world,player,MemoryAt(new int2(5,0)),out _);
  Check(inside.Count>0&&inside.TrueForAll(c=>c.progress&&c.life.MatchesGoal)&&away.Count>0&&away.TrueForAll(c=>!c.progress),
   "실기5 고칠 것 6 (가): under an area goal the area's chest gives goal progress, a chest outside the area does not");
  AIApproach.Blocked=t=>true;
  var noWayRows=ErrandsAt(world,player,MemoryAt(new int2(3,0)),out string noWay);
  Check(noWayRows.Count==0&&noWay!=null&&noWay.Contains("아는 길 없음"),"실기5 고칠 것 6 (가): the area's chest with no known way gives no errand, only the fact: "+noWay);
  AIApproach.Blocked=null;
  AIBase.Memories.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIGoals.GoalRevision++;
 }
}
