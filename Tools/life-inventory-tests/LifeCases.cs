using Unity.Entities;
using Unity.Mathematics;
static partial class Program {
// The remembered chest a life selection's where names (the storage errands are per chest).
static AIBase.ChestMem ChestMemory(string where)=>AIBase.KnownChests().Find(c=>$"chest:{c.tile.x},{c.tile.y}"==where);
static void LifeCases() {
 var(w,p,b)=Setup();var(chest,box)=Chest(w);for(int i=8;i<20;i++)box.Add(default);
 var inventory=w.EntityManager.GetBuffer<InventoryBuffer>(chest);var config=inventory[0];config.size=20;config.maxSize=20;inventory[0]=config;
 for(int i=0;i<20;i++)box[i]=Item(ObjectID.Wood,i,10+i);
 Goal(w,p,new(){kind=GoalKind.Take,item=ObjectID.Wood,count=3,where="chest:1,0"});
 var selection=new LifeSelection {Branch="inventory",Mode="take",Where="chest:1,0",RequestedCount=3,MatchesGoal=true,Goal=AIGoals.Goal};
 // 상자 트리 재설계 (사용자 결정 2026-11-10): the life storage chest step is chosen to the end from the chest memory — a
 // never-opened chest offers only the look errand; a remembered one its kinds as take errands (walk, open, compare, move, close)
 var closed=AIInventory.LifeErrands(w,p,Observe(w,p),"",selection,ChestMemory("chest:1,0"),out _);
 Check(closed.Count==1&&closed[0].inventory.mode=="errand_look"&&closed[0].inventory.label.Contains("열어"),"상자 트리: a never-opened chest offers only the look errand");
 var looking=Start(w,p,closed[0].inventory);
 Check(looking.Status==SkillStatus.Done&&!AIInventory.ChestIsOpen&&AIBase.OwnChests()[0].openedUnix>0,"상자 트리: the look errand walks, opens, remembers the contents and closes the chest");
 var errands=AIInventory.LifeErrands(w,p,Observe(w,p),"",selection,ChestMemory("chest:1,0"),out _);
 var leaf=errands.Find(x=>x.inventory.mode=="errand_take");
 Check(leaf!=null&&leaf.inventory.errandItem==ObjectID.Wood&&leaf.inventory.count==3&&leaf.inventory.errandRemembered>0&&leaf.life.MatchesGoal,"상자 트리: after the look the chest step offers the remembered Wood with the request's 3 (goal bound)");
 var direct=AIInventory.ExactCandidate(w,p,Observe(w,p),"",new LifeSelection{Branch="inventory",Mode="take",Where="chest:1,0",Item="Wood",Slot=0,RequestedCount=3,MatchesGoal=true,Goal=AIGoals.Goal});
 Check(direct!=null&&direct.inventory.mode=="errand_take"&&direct.key==leaf.key+":s0"&&direct.inventory.errandExactSlot&&direct.inventory.errandSlot==0&&direct.inventory.count==3,"상자 트리: a closed chest keeps the requested source slot distinct from an unrestricted take");
 var moving=Start(w,p,leaf.inventory);
 Check(AIInventory.ChestIsOpen&&AICraft.Requests.Last().mode=="move"&&AICraft.Requests.Last().count==3,"상자 트리: at the chest the errand opens it and queues one normal MoveAmount of the requested 3");
 box[0]=Item(ObjectID.Wood,0,7);b[0]=Item(ObjectID.Wood,0,3);moving.Tick(w,p,1);moving.Tick(w,p,2);
 Check(moving.Status==SkillStatus.Done&&moving.ConfirmedReceived==3&&!AIInventory.ChestIsOpen&&AIInventory.GoalDone(w,p,out _),"상자 트리: the errand observes the main receipt, closes the chest and completes the take goal");
 (w,p,b)=Setup();(chest,box)=Chest(w);box[0]=Item(ObjectID.Wood,0,10);b[0]=Item(ObjectID.Wood,0,5);
 Goal(w,p,new(){kind=GoalKind.Take,item=ObjectID.Wood,count=1,where="chest:1,0"});
 selection=new(){Branch="inventory",Mode="store",Where="chest:1,0",Slot=0,RequestedCount=1,MatchesGoal=false};
 var inspect=AIInventory.CandidatesFor(w,p,Observe(w,p),"",new(){kind=GoalKind.Store,count=1,where="chest:1,0",slot=0},null)[0];Start(w,p,inspect.inventory);
 leaf=AIInventory.ExactCandidate(w,p,Observe(w,p),"",selection);
 Check(leaf.inventory.goal==null,"separate life query never binds a temporary request to the current goal");
 moving=Start(w,p,leaf.inventory);b[0]=Item(ObjectID.Wood,0,4);box[0]=Item(ObjectID.Wood,0,11);moving.Tick(w,p,1);
 Check(moving.Status==SkillStatus.Done&&!AIInventory.GoalDone(w,p,out _),"separate store receipt leaves the original take goal uncompleted");
 selection.Mode="take";selection.Slot=0;selection.Goal=AIGoals.Goal;selection.MatchesGoal=true;
 leaf=AIInventory.ExactCandidate(w,p,Observe(w,p),"",selection);box[0]=Item(ObjectID.Wood,1,11);
 Check(AIInventory.Stale(w,p,leaf.inventory)!=null,"life execute rejects a source variation replaced after selection instead of substituting");
 (w,p,b)=Setup();(chest,box)=Chest(w);for(int i=8;i<20;i++)box.Add(default);inventory=w.EntityManager.GetBuffer<InventoryBuffer>(chest);config=inventory[0];config.size=20;config.maxSize=20;inventory[0]=config;box[0]=Item(ObjectID.Wood,0,10);box[17]=Item(ObjectID.CopperOre,2,40);
 Goal(w,p,new(){kind=GoalKind.Take,item=ObjectID.Wood,count=3,where="chest:1,0"});
 selection=new(){Branch="inventory",Mode="take",Where="chest:1,0",RequestedCount=3,MatchesGoal=true,Goal=AIGoals.Goal};
 // the open-chest exact slot path stays for a chest opened by the goal-bound inspect (it is no chest mode)
 inspect=AIInventory.CandidatesFor(w,p,Observe(w,p),"",new(){kind=GoalKind.Take,item=ObjectID.Wood,where="chest:1,0",count=3},null).Find(c=>c.inventory?.mode=="inspect");Start(w,p,inspect.inventory);
 selection.Slot=17;leaf=AIInventory.ExactCandidate(w,p,Observe(w,p),"",selection);
 Check(leaf.itemId==ObjectID.CopperOre&&leaf.itemVariation==2&&leaf.itemCount==1&&!leaf.life.MatchesGoal&&leaf.life.Goal==null&&leaf.inventory.goal==null,"actual source Ore identity resolves before quantity/progress binding and limits a separate take to one");
 moving=Start(w,p,leaf.inventory);box[17]=Item(ObjectID.CopperOre,2,39);b[leaf.inventory.to]=Item(ObjectID.CopperOre,2,1);moving.Tick(w,p,1);
 Check(moving.Status==SkillStatus.Done&&moving.ConfirmedReceived==1&&AIInventory.MovedForGoal(AIGoals.Goal)==0,"actual Ore receipt never advances original Wood transfer progress");
 selection.Slot=0;leaf=AIInventory.ExactCandidate(w,p,Observe(w,p),"",selection);
 Check(leaf.itemId==ObjectID.Wood&&leaf.itemCount==3&&leaf.life.MatchesGoal&&ReferenceEquals(leaf.inventory.goal,AIGoals.Goal),"actual Wood slot resolves back to the original three-unit remaining request");
 moving=Start(w,p,leaf.inventory);box[0]=Item(ObjectID.Wood,0,7);b[leaf.inventory.to]=Item(ObjectID.Wood,0,3);moving.Tick(w,p,2);
 Check(moving.Status==SkillStatus.Done&&AIInventory.MovedForGoal(AIGoals.Goal)==3&&AIInventory.GoalDone(w,p,out _),"actual Wood three-unit receipt advances exactly three and completes only its own goal");
 (w,p,b)=Setup();(chest,box)=Chest(w);b[0]=Item(ObjectID.Wood,0,10);b[17]=Item(ObjectID.CopperOre,1,20);Goal(w,p,new(){kind=GoalKind.Store,item=ObjectID.Wood,count=3,where="chest:1,0"});selection=new(){Branch="inventory",Mode="store",Where="chest:1,0",Slot=17,RequestedCount=3,MatchesGoal=true,Goal=AIGoals.Goal};
 inspect=AIInventory.CandidatesFor(w,p,Observe(w,p),"",new(){kind=GoalKind.Store,where="chest:1,0",count=3},AIGoals.Goal).Single();Start(w,p,inspect.inventory);leaf=AIInventory.ExactCandidate(w,p,Observe(w,p),"",selection);
 Check(leaf.itemCount==1&&leaf.inventory.goal==null&&!leaf.life.MatchesGoal,"separate storage resolves the actual non-goal item before selecting one-unit quantity");
 moving=Start(w,p,leaf.inventory);b[17]=Item(ObjectID.CopperOre,1,19);box[leaf.inventory.to]=Item(ObjectID.CopperOre,1,1);moving.Tick(w,p,1);
 Check(moving.Status==SkillStatus.Done&&AIInventory.MovedForGoal(AIGoals.Goal)==0,"separate Ore storage receipt leaves original Wood storage progress unchanged");
 }
}