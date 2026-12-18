using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
partial class Program {
 static int checks,failed;
 static void Check(bool pass,string text){checks++;if(!pass)failed++;Console.WriteLine((pass?"  [OK] ":"  [FAIL] ")+text);}
 static ContainedObjectsBuffer Item(ObjectID id,int amount,int variation=0)=>new(){objectData=new(){objectID=id,amount=amount,variation=variation}};
 static (World,Entity,DynamicBuffer<ContainedObjectsBuffer>) Setup(){
  AIAgent.Cur=new();AIInventory.Reset();AIBase.Memories.Clear();
  var world=new World();var player=new Entity{Index=1,Version=2};var bag=new DynamicBuffer<ContainedObjectsBuffer>();for(int i=0;i<60;i++)bag.Add(default);
  bag[0]=Item(ObjectID.Wood,20);world.EntityManager.PutBuffer(player,bag);
  var inventories=new DynamicBuffer<InventoryBuffer>();inventories.Add(new(){startIndex=0,size=40});world.EntityManager.PutBuffer(player,inventories);
  world.EntityManager.Put(player,new LocalTransform());world.EntityManager.Put(player,new CraftingCD{outputSlotIndex=50});world.EntityManager.PutBuffer(player,new DynamicBuffer<CanCraftObjectsBuffer>());
  world.EntityManager.PutBuffer(player,new DynamicBuffer<UIActionBuffer>());world.EntityManager.Put(new(){Index=90},new Unity.NetCode.NetworkTime());world.EntityManager.Put(new(){Index=91},new PugDatabase.DatabaseBankCD{databaseBankBlob=new object()});
  PugDatabase.Data[(int)ObjectID.Torch]=new(){isStackable=true,initialAmount=2,requiredObjectsToCraft=new(){Values=new[]{new ObjectWithAmount{objectID=ObjectID.Wood,amount=1}}}};
  for(int i=2;i<=3;i++){var station=new Entity{Index=i,Version=7};world.EntityManager.Put(station,new ObjectDataCD{objectID=ObjectID.WoodenWorkBench});world.EntityManager.Put(station,new LocalTransform{Position=new(i-1,0,0)});world.EntityManager.Put(station,new CraftingCD());var recipes=new DynamicBuffer<CanCraftObjectsBuffer>();recipes.Add(new(){objectID=ObjectID.Torch,amount=1});world.EntityManager.PutBuffer(station,recipes);}
  return(world,player,bag);
 }
 static int Main(){
  var(world,player,bag)=Setup();var observation=AIObservation.Take(world,player,false);
  var selection=new LifeSelection{Branch="craft",Item="Torch",RequestedCount=3};
  var places=AICraft.CraftPlaces(world,player,observation,ObjectID.Torch);
  Check(places.Count(x=>x.usable)==2&&places.Where(x=>x.usable).All(x=>x.id.StartsWith("station:")),"known item gives both currently observed manual stations as craft places");
  selection.Where="station:WoodenWorkBench@2,0";
  var direct=AICraft.ExactCandidate(world,player,observation,"",selection);
  var placeSelection=selection.Copy();placeSelection.Where=places.Where(x=>x.usable).Select(x=>x.id).Single(x=>x=="station:WoodenWorkBench@2,0");
  var leaf=AICraft.ExactCandidate(world,player,observation,"",placeSelection);
  Check(direct!=null&&leaf!=null&&leaf.key==direct.key&&direct.entity.Index==3&&direct.craft.Station.Version==7,"the craft place supply and the direct entrance freeze the same second station and entity version");
  Check(direct.craft.BaseOutput==2&&direct.craft.Calls==2&&direct.itemCount==2&&direct.craft.ExpectedOutput==4,"output-two recipe distinguishes request-three items, ceil two craft calls and expected surplus one");
  var skill=(CraftSkill)AICraft.Make(direct);Check(skill.Key==direct.key&&skill.Start(world,player,0),"production CraftSkill accepts frozen recipe and preserves candidate key");
  skill.Tick(world,player,0);var queue=world.EntityManager.GetBuffer<UIActionBuffer>(player);
  Check(queue.Length==1&&queue[0].actionData.action==UIInputAction.Craft&&queue[0].actionData.craftActionData.craftingEntity.Index==3&&queue[0].actionData.craftActionData.amount==2,"normal UI Craft request carries exact station and craft amount");
  bag[0]=Item(ObjectID.Wood,18);bag[50]=Item(ObjectID.Torch,4);skill.Tick(world,player,1);
  Check(skill.Status==SkillStatus.Running&&skill.ConfirmedReceived==0&&skill.ConfirmedWork==2&&queue.Length==2,"produced cursor output records work while normal stow request does not imply bag receipt");
  skill.Tick(world,player,12);Check(skill.Status==SkillStatus.Running&&skill.ConfirmedReceived==0&&queue.Length==2,"cursor residual stays pending without false Done, repeated request or elapsed-time cancellation");
  bag[1]=Item(ObjectID.Torch,5);bag[50]=default;skill.Tick(world,player,13);
  Check(skill.Status==SkillStatus.Done&&skill.ConfirmedReceived==5,"actual main inventory receipt includes observed dynamic bonus and cursor clear");
  // 가방상자 실기결함 6 (live t=1213.2): the first moment's cursor observation stayed beside the Done line ("main received 0", "커서 … 잔류") and went to the upper report
  Check(skill.Facts.Exists(f=>f.Contains("main received 0")&&f.Contains("넣기 전 관측; 이후 main 수령 5 확인"))&&!skill.Facts.Exists(f=>f.Contains("main received 0")&&!f.Contains("넣기 전 관측")),"실기결함 6: the stow fact made before the receipt says so once the receipt is seen ("+string.Join(" | ",skill.Facts)+")");
  Check(!skill.ExecutionObservations.Exists(x=>x.Contains("잔류")),"실기결함 6: the result for the upper report keeps the completion only (no cursor residue observation)");
  // 가방상자-결함수정 S1 (2026-11-10): the output needs room in the main bag; a stow that empties the cursor without any receipt fails with the fact
  (world,player,bag)=Setup();direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);for(int i=1;i<40;i++)bag[i]=Item(ObjectID.Wood,9999,i);
  var full=(CraftSkill)AICraft.Make(direct);Check(!full.Start(world,player,0)&&full.Reason.Contains("받을 빈 칸"),"S1: a craft with no main bag room for the output is refused before the request");
  (world,player,bag)=Setup();direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);
  bag[0]=Item(ObjectID.Wood,18);bag[50]=Item(ObjectID.Torch,4);skill.Tick(world,player,1);bag[50]=default;skill.Tick(world,player,2);skill.Tick(world,player,3);
  Check(skill.Status==SkillStatus.Failed&&skill.Reason.Contains("떨어뜨렸을 수 있음"),"S1: a cursor emptied by the stow with no main receipt ends with the drop fact instead of waiting forever");
  (world,player,bag)=Setup();direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);var material=bag[0];material.auxDataIndex=44;bag[0]=material;
  Check(AICraft.Stale(world,player,direct)!=null&&!AICraft.Make(direct).Start(world,player,0),"material identity replaced after selection is stale in both action and skill entrance");
  (world,player,bag)=Setup();direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);var recipes=world.EntityManager.GetBuffer<CanCraftObjectsBuffer>(direct.entity);recipes[0]=new(){objectID=ObjectID.Torch,amount=2};
  Check(AICraft.Stale(world,player,direct)!=null,"recipe amount changed after selection cannot silently execute another batch");
  world.EntityManager.Put(direct.entity,new CraftingCD{craftingType=CraftingType.ProcessResources});selection.Where="";
  Check(AICraft.CraftPlaces(world,player,AIObservation.Take(world,player,false),ObjectID.Torch).All(x=>!x.usable||x.id!="station:WoodenWorkBench@2,0"),"automatic process station is excluded from manual craft places");
  (world,player,bag)=Setup();selection.Where="station:WoodenWorkBench@2,0";direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);bag[0]=Item(ObjectID.Wood,18);bag[50]=Item(ObjectID.Torch,4,3);skill.Tick(world,player,1);
  Check(skill.Status==SkillStatus.Running&&skill.ConfirmedReceived==0&&world.EntityManager.GetBuffer<UIActionBuffer>(player).Length==1,"unexpected output variation is not stowed or counted as selected recipe output");
  (world,player,bag)=Setup();direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);bag[1]=Item(ObjectID.Torch,4);skill.Tick(world,player,1);
  Check(skill.Status==SkillStatus.Running&&skill.ConfirmedWork==0&&skill.ConfirmedReceived==0,"coincidental output gain without own requested material consumption does not establish craft receipt");
  (world,player,bag)=Setup();var goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=3,startCount=0};AIGoals.Goal=goal;selection.Goal=goal;selection.MatchesGoal=true;selection.RequestedCount=3;bag[1]=Item(ObjectID.Torch,2);direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(direct.craft.Calls==1&&direct.life.RequestedCount==1,"current main inventory acquisition narrows remaining craft quantity even without a craft progress receipt");
  bag[1]=Item(ObjectID.Torch,3);Check(AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection)==null,"current main inventory fulfillment prevents another exact craft request");
  (world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,2);goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=3,startCount=0,where="station:WoodenWorkBench@2,0"};AIGoals.Goal=goal;
  var prep=AIBrain.TestPrep(world,player,out var wanted);var prepared=prep.Single(x=>x.kind=="craft");selection=AILife.ForGoal(goal);var exactLeaf=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(exactLeaf!=null&&prepared.key==exactLeaf.key&&prepared.craft.Calls==2&&prepared.craft.Costs.Single().need==2,"production Prep offers the same exact output-two recipe for goal three with actual Wood two cost");
  Check(!wanted.Contains(ObjectID.Wood)&&!AIBase.Missing.ContainsKey(ObjectID.Wood),"production Prep does not apply the legacy three-item materials gate to a two-call recipe");
  bag[0]=Item(ObjectID.Wood,1);prep=AIBrain.TestPrep(world,player,out wanted);
  Check(!prep.Any(x=>x.kind=="craft")&&AIBase.Missing[ObjectID.Wood]==1&&AIBrain.PrepNote.Contains("1개 더"),"production Prep reports actual Wood shortage one for two craft calls rather than legacy shortage two");
  bool canCraft=AICraft.ReadRecipe(world,player,new Entity{Index=3,Version=7},ObjectID.Torch,3,out var unavailableRecipe,out string shortage);
  Check(!canCraft&&unavailableRecipe.Costs.Single().need==2&&shortage.Contains("1개 부족"),"non-executable recipe retains the same runtime output/cost metadata for accurate preparation facts");
  LargeQuantityChecks();
  ChestAndMemoryChecks();
  PlannedTakeChecks();
  CraftDiagnosisChecks();
  Bagfix3CraftChecks();
  ChainOpenChecks();
  Bagfix4LifeChecks();Bagfix4NoWayChecks();Bagfix4LifeCloseChecks();
  Bagfix5LifeStoreGoalItemChecks();Bagfix5WalledStandChecks();Bagfix5LifePlaceMarkChecks();
  ChoiceHeadProductionChecks();
  CompletedInventoryMoveNoteChecks();
  PreStowTrackingChecks();
  FarmEndedSuppressionChecks();
  FacilityConfirmations();
  BatchRepairAILifeChecks();
  UiActionFreeTickChecks();
  BossStatueActivationChecks();
  Console.WriteLine(failed==0?$"LIFE CRAFT CHECKS OK ({checks})":$"FAILED {failed} of {checks}");return failed;
 }
 // 2026-11-08 gaps: every chest within 10 tiles of the station supplies materials (shared chests, host's included), and a
 // remembered auto-process station is not offered as a craft place.
 static Entity Chest(World world,int index,float x,ObjectID id,int amount){
  var chest=new Entity{Index=index,Version=1};world.EntityManager.Put(chest,new InventoryAutoTransferEnabledCD());world.EntityManager.Put(chest,new ObjectDataCD{objectID=ObjectID.Chest});world.EntityManager.Put(chest,new LocalTransform{Position=new(x,0,0)});
  var inv=new DynamicBuffer<InventoryBuffer>();inv.Add(new(){startIndex=0,size=4});world.EntityManager.PutBuffer(chest,inv);var buf=new DynamicBuffer<ContainedObjectsBuffer>();for(int i=0;i<4;i++)buf.Add(default);buf[1]=Item(id,amount);world.EntityManager.PutBuffer(chest,buf);return chest;
 }
 static void ChestAndMemoryChecks(){
  var(world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.None};bag[0]=Item(ObjectID.Wood,1);
  var selection=new LifeSelection{Branch="craft",Item="Torch",RequestedCount=3,Where="station:WoodenWorkBench@2,0"};
  Check(AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection)==null,"bag one Wood alone cannot pay the two-call recipe");
  var far=Chest(world,70,30,ObjectID.Wood,9);
  Check(AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection)==null,"a chest beyond 10 tiles of the station does not supply materials");
  var near=Chest(world,71,5,ObjectID.Wood,5);
  var direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(direct!=null&&direct.craft.Calls==2&&direct.craft.ChestMaterials.Count>0,"a near chest of any owner covers the shortfall and binds the chest material slot");
  Check(AICraft.CraftChests(world,player,direct.craft.Station).Count==1&&AICraft.ChestMaterialCount(world,player,direct.craft.Station,ObjectID.Wood)==5,"craft chest set and material count follow the server's nearby-chest rule");
  {
   // 검수 작은 것 3 (smelt): a station that is itself an InventoryAutoTransferEnabledCD entity with an inventory is never one of its own nearby chests
   var self=Chest(world,72,2,ObjectID.Wood,7);
   Check(AICraft.CraftChests(world,player,self).All(e=>e!=self)&&AICraft.CraftChests(world,player,self).Contains(near)&&AICraft.ChestMaterialCount(world,player,self,ObjectID.Wood)==5,"small 3: the station is not counted as its own nearby chest (its input is not material twice)");
   world.EntityManager.Remove(self);
  }
  var skill=(CraftSkill)AICraft.Make(direct);Check(skill.Start(world,player,0),"chest-supplied craft starts");skill.Tick(world,player,0);
  var chestBuf=world.EntityManager.GetBuffer<ContainedObjectsBuffer>(near);bag[0]=default;chestBuf[1]=Item(ObjectID.Wood,4);bag[50]=Item(ObjectID.Torch,4);skill.Tick(world,player,1);
  Check(skill.ConfirmedWork==2,"bag plus chest consumption corroborates the produced output");
  (world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.None};bag[0]=Item(ObjectID.Wood,1);near=Chest(world,71,5,ObjectID.Wood,5);
  direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);chestBuf=world.EntityManager.GetBuffer<ContainedObjectsBuffer>(near);chestBuf[1]=Item(ObjectID.Wood,2);
  Check(AICraft.Stale(world,player,direct)!=null,"a changed chest material slot makes the selected craft stale");
  (world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.None};
  var furnacePrefab=new Entity{Index=1000+(int)ObjectID.Furnace};world.EntityManager.Put(furnacePrefab,new CraftingCD{craftingType=CraftingType.ProcessResources});var fr=new DynamicBuffer<CanCraftObjectsBuffer>();fr.Add(new(){objectID=ObjectID.CopperBar,amount=1});world.EntityManager.PutBuffer(furnacePrefab,fr);
  AIMemory.Remembered.Clear();AIMemory.Remembered.Add(new AIMemory.Station{id=ObjectID.Furnace,tile=new int2(30,0)});
  var places=AICraft.CraftPlaces(world,player,AIObservation.Take(world,player,false),ObjectID.CopperBar);
  Check(places.All(x=>!x.usable),"a remembered furnace is not offered as a craft place");
  // F4 (review-20261108-late): the remembered furnace path says why (entry + log) instead of skipping silently
  Check(places.Any(x=>!x.usable&&x.text.Contains("화면 밖 기억한 자동 가공 시설"))&&AIPlayerSpikeMod.Logs.Any(x=>x.Contains("craft exact CopperBar at station:Furnace@30,0")),"F4: a remembered furnace gives a reason entry and a craft exact log line");
  Check(AICraft.RememberedStationFor(world,player,ObjectID.CopperBar)==null&&AIPlayerSpikeMod.Logs.Any(x=>x.Contains("기억한 자동 가공 시설은 제작처로 세지 않음")),"F4: RememberedStationFor never returns a furnace for its output, and logs why");
  // 2026-11-08 자동 가공: the real preparation path turns a furnace-only result into the smelt note — no craft step, no
  // 'walk to the remembered station, it can be made there' option
  AISmelt.SmeltOnly.Add(ObjectID.CopperBar);
  AIGoals.Goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.CopperBar,count=3,startCount=0};
  var smeltPrep=AIBrain.TestPrep(world,player,out _);
  Check(!smeltPrep.Any(x=>x.kind=="craft"||x.walkTarget==WalkTargetKind.CraftStation)&&AIBrain.PrepNote.Contains("CopperBar 3개 더")&&AIBrain.PrepNote.Contains("자동 가공 품목")&&!AIBrain.PrepNote.Contains("에서 만듦"),"auto processing: CopperBar's preparation is the smelt note, not 'made at Furnace': "+AIBrain.PrepNote);
  // 검수 작은 것 10: the ore is counted as the put step counts it (bag + chests near the furnace): enough there is not missing
  AIBase.ResetMissing();AISmelt.Material=(ObjectID.CopperOre,5,15);AIBrain.TestPrep(world,player,out _);
  bool enoughNear=!AIBase.Missing.ContainsKey(ObjectID.CopperOre);
  AIBase.ResetMissing();AISmelt.Material=(ObjectID.CopperOre,5,9);AIBrain.TestPrep(world,player,out _);
  Check(enoughNear&&AIBase.Missing.TryGetValue(ObjectID.CopperOre,out int oreMiss)&&oreMiss==6,"small 10: 15 ore in the bag and the furnace's nearby chests cover 3 bars (nothing missing); 9 there leave 6 missing");
  AISmelt.Material=null;AIBase.ResetMissing();
  AISmelt.SmeltOnly.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};
  AIMemory.Remembered.Clear();
 }
 // ChainInputFor: what can be crafted is the button stations' recipes — a process station's results (a furnace's
 // CopperBar) are not, even when that station kind is seen; the button station's recipe is
 static void ChainOpenChecks(){
  var(world,player,bag)=Setup();
  var wb=new Entity{Index=1000+(int)ObjectID.WoodenWorkBench};world.EntityManager.Put(wb,new CraftingCD());var wr=new DynamicBuffer<CanCraftObjectsBuffer>();wr.Add(new(){objectID=ObjectID.Torch,amount=1});world.EntityManager.PutBuffer(wb,wr);
  var fu=new Entity{Index=1000+(int)ObjectID.Furnace};world.EntityManager.Put(fu,new CraftingCD{craftingType=CraftingType.ProcessResources});var fr=new DynamicBuffer<CanCraftObjectsBuffer>();fr.Add(new(){objectID=ObjectID.CopperBar,amount=1});world.EntityManager.PutBuffer(fu,fr);
  ResetPrefabCaches();AIKnowledge.Kinds=new(){ObjectID.WoodenWorkBench,ObjectID.Furnace};
  var c=AICraft.ChainInputFor(world,player);
  Check(c.Open.Contains("Torch")&&!c.Open.Contains("CopperBar")&&c.StationRecipes.ContainsKey("WoodenWorkBench")&&!c.StationRecipes.ContainsKey("Furnace")&&!AICraft.KnownRecipe(world,player,ObjectID.CopperBar,out _),
   $"M3 open set: a seen furnace (ProcessResources) opens no craft of CopperBar, a seen workbench opens Torch (open: {string.Join(",",c.Open)})");
  // a workbench only in the bag: the place words name it (the maintenance facts' 'where to make it new' read them)
  world.EntityManager.Remove(new Entity{Index=2,Version=7});world.EntityManager.Remove(new Entity{Index=3,Version=7});AIKnowledge.Kinds=new(){ObjectID.WoodenWorkBench};ResetPrefabCaches();
  var inBag=AICraft.ChainInputFor(world,player,null,new Dictionary<ObjectID,int>{[ObjectID.WoodenWorkBench]=1});
  bool known=AICraft.KnownRecipe(world,player,ObjectID.Torch,out string where,recordWhy:false,input:inBag);
  Check(known&&where=="WoodenWorkBench(가방에 1개 — 놓아야 씀)",$"M3 place words: a bag workbench is named where Torch is made ('{where}')");
  ResetPrefabCaches();
 }
 // 가방상자 실기2 [5] (2026-11-10, dev-58 need2): a remembered out-of-view station's 'go and check' walk was the only craft
 // candidate, so the preparation skipped the shortage count (no NoteMissing, no need on the bag menu), the station step of the
 // life list said a fixed sentence instead of the real shortage, and the walk said nothing of the known bag materials.
 static void ResetPrefabCaches(){foreach(var n in new[]{"_prefabRecipes","_prefabManual","_prefabBossStatue"})((System.Collections.IDictionary)typeof(AICraft).GetField(n,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null)).Clear();}
 static void Bagfix3CraftChecks(){
  var(world,player,bag)=Setup();world.EntityManager.Remove(new Entity{Index=3,Version=7});bag[0]=Item(ObjectID.Wood,1);
  var prefab=new Entity{Index=1000+(int)ObjectID.WoodenWorkBench};world.EntityManager.Put(prefab,new CraftingCD());var pr=new DynamicBuffer<CanCraftObjectsBuffer>();pr.Add(new(){objectID=ObjectID.Torch,amount=1});world.EntityManager.PutBuffer(prefab,pr);
  ResetPrefabCaches();   // the workbench prefab comes in here; AICraft's per-process prefab caches were filled without it by the checks before (AICraftChain reads them on every preparation)
  AIMemory.Remembered.Clear();AIMemory.Remembered.Add(new AIMemory.Station{id=ObjectID.WoodenWorkBench,tile=new int2(30,0)});
  // The known wood is initially outside both workbenches' ten-tile crafting range.
  AIBase.Memories.Clear();var mem=new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(15,5),openedUnix=1};mem.items[ObjectID.Wood]=5;AIBase.Memories.Add(mem);
  var goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=3,startCount=0};AIGoals.Goal=goal;AIBase.ResetMissing();
  var station = AIMemory.Remembered.Single();
  var prep=AIBrain.TestPrep(world,player,out _);
  Check(!prep.Any(x=>x.kind=="craft" || x.life?.Where=="station:WoodenWorkBench@30,0")
    && AICraft.IsMaterialShortAt(world,player,ObjectID.Torch,station.tile,"station:WoodenWorkBench@30,0")
    && AIBase.Missing.TryGetValue(ObjectID.Wood,out int shortBy) && shortBy==1,
    "BF3-5: confirmed material shortage blocks a walk to the remembered station and records the missing wood: "+AIBrain.PrepNote);
  var unopened=new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(29,0)};
  AIBase.Memories.Add(unopened);AIBase.ResetMissing();
  prep=AIBrain.TestPrep(world,player,out _);
  var walk=prep.FirstOrDefault(x=>x.kind!="craft"&&x.life?.Where=="station:WoodenWorkBench@30,0"&&x.craftWalk==CraftRole.CheckWalk);
  Check(walk!=null&&!prep.Any(x=>x.kind=="craft"),"BF3-5 setup: the remembered station gives only the 'go and check' walk ("+string.Join(" | ",prep.Select(x=>x.kind+":"+x.key))+")");
  Check(AIBase.Missing.TryGetValue(ObjectID.Wood,out int miss)&&miss==1&&AIBrain.PrepNote.Contains("1개 더"),"BF3-5a: a walk-only result still counts the visible station's real shortage (Wood 1 missing, the need for the bag menu): "+AIBrain.PrepNote);
  Check(walk!=null&&AICraft.TakeFirstWalks.Contains(walk.key),"BF3-5d: a remembered chest outside the station's 10-tile range marks the walk as take-first");
  var listed=new List<AICandidate>(prep){new AICandidate{kind="take",key="take:9:Wood"}};AIBrain.TestWalksAfterTakes(listed);
  Check(listed.Last()==walk&&listed.IndexOf(listed.Single(x=>x.kind=="take"))<listed.IndexOf(walk),"BF3-5d: the walk comes after the take option when a remembered chest holds the missing material");
  AIBase.Memories.Remove(unopened);mem.tile=new int2(28,0);prep=AIBrain.TestPrep(world,player,out _);walk=prep.First(x=>x.life?.Where=="station:WoodenWorkBench@30,0"&&x.craftWalk==CraftRole.CheckWalk);
  listed=new List<AICandidate>(prep){new AICandidate{kind="take",key="take:9:Wood"}};AIBrain.TestWalksAfterTakes(listed);
  Check(!AICraft.TakeFirstWalks.Contains(walk.key)&&listed.Last().kind=="take","BF3-5d: a chest within 10 tiles of that station holds it: the walk keeps its place");
  mem.tile=new int2(15,5);AIBase.Memories.Add(unopened);prep=AIBrain.TestPrep(world,player,out _);
  var sel=AILife.ForGoal(goal);sel.Where="station:WoodenWorkBench@1,0";
  var leaf=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",sel);
  Check(leaf==null&&AICraft.LastExactWhy.Contains("부족")&&AICraft.LastExactWhy.Contains("Wood"),"BF3-5c: the visible station's exact craft is refused with the real shortage (LastExactWhy): "+AICraft.LastExactWhy);
  PlaceChecks(world,player,goal,walk);
  mem.tile=new int2(5,5);
  // 검수 1 지적 5: no station in view; remembered A (nearer, no way) and B (its walk). The walk is the way — no "build a new
  // station first" step beside it (before: RememberedStationFor picked A, no way, no station in the bag → the new-station target)
  world.EntityManager.Remove(new Entity{Index=2,Version=7});AIMemory.Remembered.Clear();
  AIMemory.Remembered.Add(new AIMemory.Station{id=ObjectID.WoodenWorkBench,tile=new int2(5,0)});AIMemory.Remembered.Add(new AIMemory.Station{id=ObjectID.WoodenWorkBench,tile=new int2(30,0)});
  AIApproach.Blocked=t=>t.Exists(x=>Math.Abs(x.x-5)<=2&&Math.Abs(x.y)<=2);AIBase.ResetMissing();
  prep=AIBrain.TestPrep(world,player,out var wanted5);
  Check(prep.Exists(x=>x.life?.Where=="station:WoodenWorkBench@30,0"&&x.craftWalk==CraftRole.CheckWalk)&&!prep.Exists(x=>x.life?.Where=="station:WoodenWorkBench@5,0")&&AIBase.Missing.ContainsKey(ObjectID.Wood)
   &&!AIBrain.PrepNote.Contains("만들어 놓아야")&&!AIBrain.PrepNote.Contains("제작대가 보이지 않음")&&!wanted5.Contains(ObjectID.WoodenWorkBench),
   "BF3-5 검수 1 지적 5: the walk to the remembered B is the way; the shortage is noted and no new-station step comes beside it: "+AIBrain.PrepNote+" | "+string.Join(" | ",prep.Select(x=>x.key)));
  AIApproach.Blocked=null;
  AIBase.Memories.Clear();AIMemory.Remembered.Clear();AIGoals.Goal=new AIGoal{kind=GoalKind.None};AIBase.ResetMissing();
 }
 // 가방상자 실기2 검수 1 지적 2 (dev-58 #139: at the visible CopperWorkbench@-44,16 only the walk to the remembered @-18,37 was
 // offered): the goal's where fixes the place the preparation tries. No where: the remembered station's walk is offered; a goal
 // pinned to the visible station tries only it (its real shortage, no walk to the other); pinned to the remembered one, its walk.
 static void PlaceChecks(World world,Entity player,AIGoal goal,AICandidate walk){
  if(walk==null){Check(false,"place checks: no walk to check");return;}
  string before=goal.where;
  var open=AIBrain.TestPrep(world,player,out _);
  Check(open.Exists(c=>c.key==walk.key),"BF3-5b place: with no where the walk to the remembered station is offered ("+string.Join(" | ",open.Select(c=>c.key))+")");
  goal.where="station:WoodenWorkBench@1,0";
  var visible=AIBrain.TestPrep(world,player,out _);
  Check(!visible.Exists(c=>c.key==walk.key)&&!visible.Exists(c=>c.life!=null&&c.life.Where=="station:WoodenWorkBench@30,0"),
   "BF3-5b place: a goal pinned to the visible station offers no walk to the other (remembered) station ("+string.Join(" | ",visible.Select(c=>c.key))+")");
  Check(AICraft.LastExactWhy.Contains("부족")&&AICraft.LastExactWhy.Contains("Wood"),"BF3-5c place: the pinned visible station's refusal is the real shortage: "+AICraft.LastExactWhy);
  goal.where="station:WoodenWorkBench@30,0";
  var remembered=AIBrain.TestPrep(world,player,out _);
  Check(remembered.Exists(c=>c.life?.Where=="station:WoodenWorkBench@30,0"&&c.craftWalk==CraftRole.CheckWalk),"BF3-5b place: a goal pinned to the remembered station keeps its walk ("+string.Join(" | ",remembered.Select(c=>c.key))+")");
  goal.where=before;
 }
 // 2026-11-08 craft-diagnosis (CopperBar at Furnace never offered, live 42503a6a): a visible station matching Goal.where with
 // enough materials gives the craft option; every refusal keeps its reason (LastExactWhy, the preparation note) and logs it once.
 static void CraftDiagnosisChecks(){
  var(world,player,bag)=Setup();var goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=2,startCount=0,where="station:WoodenWorkBench@2,0"};AIGoals.Goal=goal;
  var prep=AIBrain.TestPrep(world,player,out _);
  Check(prep.Count(x=>x.kind=="craft"&&x.entity.Index==3)==1&&AICraft.LastExactWhy=="","diagnosis: a visible station equal to Goal.where with enough materials gives one craft option and no refusal reason");
  goal.where="station:WoodenWorkBench@9,9";AIPlayerSpikeMod.Logs.Clear();prep=AIBrain.TestPrep(world,player,out _);
  Check(!prep.Any(x=>x.kind=="craft")&&AICraft.LastExactWhy.Contains("보이는 제작대 중 station:WoodenWorkBench@9,9와 같은 것 없음")&&AICraft.LastExactWhy.Contains("station:WoodenWorkBench@2,0[CraftingType")&&AIBrain.PrepNote.Contains("보이는 제작대 중"),"diagnosis: a Goal.where not among the visible stations names the visible station ids and types in the reason and the preparation note");
  Check(AIPlayerSpikeMod.Logs.Count(x=>x.StartsWith("BRAIN: craft exact Torch at station:WoodenWorkBench@9,9: no option"))==1,"diagnosis: the refusal is logged as 'BRAIN: craft exact'");
  AIBrain.TestPrep(world,player,out _);AIBrain.TestPrep(world,player,out _);
  Check(AIPlayerSpikeMod.Logs.Count(x=>x.StartsWith("BRAIN: craft exact Torch at station:WoodenWorkBench@9,9"))==1,"diagnosis: the same refusal is logged once, not every decision");
  goal.where="station:WoodenWorkBench@2,0";world.EntityManager.Put(new Entity{Index=3,Version=7},new CraftingCD{craftingType=CraftingType.ProcessResources});AIPlayerSpikeMod.Logs.Clear();prep=AIBrain.TestPrep(world,player,out _);
  Check(!prep.Any(x=>x.kind=="craft")&&AICraft.LastExactWhy.Contains("자동 가공 시설로 봄")&&AICraft.LastExactWhy.Contains("ProcessResources")&&AIBrain.PrepNote.Contains("자동 가공 시설로 봄")&&AIPlayerSpikeMod.Logs.Any(x=>x.Contains("ProcessResources")),"diagnosis: a visible auto-process station (furnace type) says so with its CraftingType in the reason, note and log");
  (world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,1);goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=4,startCount=0,where="station:WoodenWorkBench@2,0"};AIGoals.Goal=goal;
  var sel=AILife.ForGoal(goal);
  Check(AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",sel)==null&&AICraft.LastExactWhy.Contains("부족"),"diagnosis: a material shortage at the right station keeps the shortage as the reason");
  // 검수 작은 것 3: the shortage reason with another count is the same reason for the log (the key leaves out the numbers)
  string why1=AICraft.LastExactWhy;AIPlayerSpikeMod.Logs.Clear();
  bag[0]=Item(ObjectID.Wood,0);AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",sel);
  Check(AICraft.LastExactWhy.Contains("부족")&&AICraft.LastExactWhy!=why1&&!AIPlayerSpikeMod.Logs.Any(x=>x.StartsWith("BRAIN: craft exact")),"작은 것 3: a shortage that only changed its count is not logged again — "+why1+" -> "+AICraft.LastExactWhy);
  // 검수 작은 것 2: the same preparation note is logged once, a changed one again
  (world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=2,startCount=0,where="station:WoodenWorkBench@9,9"};
  AIPlayerSpikeMod.Logs.Clear();AIBrain.TestPrep(world,player,out _);AIBrain.TestPrep(world,player,out _);AIBrain.TestPrep(world,player,out _);
  int prepLines=AIPlayerSpikeMod.Logs.Count(x=>x.StartsWith("BRAIN: preparation:"));
  AIGoals.Goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=2,startCount=0,where="station:WoodenWorkBench@8,8"};AIBrain.TestPrep(world,player,out _);
  int after=AIPlayerSpikeMod.Logs.Count(x=>x.StartsWith("BRAIN: preparation:"));
  Check(prepLines==1&&after==2&&AIBrain.PrepNote.Contains("@8,8"),"작은 것 2: three builds with the same preparation note log it once ("+prepLines+"); a changed note is logged ("+after+")");
  (world,player,bag)=Setup();goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=2,startCount=0};AIGoals.Goal=goal;
  world.EntityManager.Put(new Entity{Index=2,Version=7},new CraftingCD{craftingType=CraftingType.ProcessResources});world.EntityManager.Put(new Entity{Index=3,Version=7},new CraftingCD{craftingType=CraftingType.ProcessResources});
  prep=AIBrain.TestPrep(world,player,out _);
  Check(!prep.Any(x=>x.kind=="craft")&&AIBrain.PrepNote.Contains("자동 가공 시설은 일반 제작 실행 범위 밖"),"diagnosis: without Goal.where, visible auto-process stations put their reason in the preparation note");
  AIGoals.Goal=new AIGoal{kind=GoalKind.None};
 }
 // Review I1/L13: only the slots the server's Craft will take from are bound (player buffer first, then the nearest
 // chests); an unrelated chest change or an inflow into a planned slot neither refuses nor stalls the craft.
 static void PlannedTakeChecks(){
  var selection=new LifeSelection{Branch="craft",Item="Torch",RequestedCount=3,Where="station:WoodenWorkBench@2,0"};
  var(world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.None};var near=Chest(world,71,5,ObjectID.Wood,5);
  var direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(direct!=null&&direct.craft.ChestMaterials.Count==0,"a bag-only craft binds no chest slot even with the same material in a near chest");
  var chestBuf=world.EntityManager.GetBuffer<ContainedObjectsBuffer>(near);chestBuf[1]=Item(ObjectID.Wood,9);chestBuf[2]=Item(ObjectID.Wood,3);
  Check(AICraft.Stale(world,player,direct)==null,"a conveyor-style change in a near chest does not make a bag-only craft stale");
  var skill=(CraftSkill)AICraft.Make(direct);Check(skill.Start(world,player,0),"bag-only craft starts after the chest changed");skill.Tick(world,player,0);
  bag[0]=Item(ObjectID.Wood,18);chestBuf[1]=Item(ObjectID.Wood,12);bag[50]=Item(ObjectID.Torch,4);skill.Tick(world,player,1);
  Check(skill.ConfirmedWork==2,"bag-only consumption is confirmed while the near chest keeps filling");
  (world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.None};bag[0]=Item(ObjectID.Wood,1);near=Chest(world,71,5,ObjectID.Wood,5);var other=Chest(world,72,6,ObjectID.Wood,4);
  direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(direct!=null&&direct.craft.ChestMaterials.Count==1&&direct.craft.ChestMaterials.Keys.Single().chest.Index==71,"only the nearest chest slot the craft takes from is bound");
  world.EntityManager.GetBuffer<ContainedObjectsBuffer>(other)[1]=Item(ObjectID.Wood,1);
  Check(AICraft.Stale(world,player,direct)==null,"a change in a farther chest the craft does not take from is not stale");
  skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);
  chestBuf=world.EntityManager.GetBuffer<ContainedObjectsBuffer>(near);bag[0]=default;chestBuf[1]=Item(ObjectID.Wood,7);bag[50]=Item(ObjectID.Torch,4);skill.Tick(world,player,1);
  Check(skill.ConfirmedWork==2,"an inflow into the planned chest slot during the craft is settled by the cursor output instead of stalling");
  (world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.None};bag[0]=Item(ObjectID.Wood,1);near=Chest(world,71,5,ObjectID.Wood,10);
  var four=new LifeSelection{Branch="craft",Item="Torch",RequestedCount=7,Where="station:WoodenWorkBench@2,0"};
  direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",four);
  Check(direct!=null&&direct.craft.Calls==4&&direct.craft.ChestMaterials.Count==1,"fixture: four calls take one Wood from the bag and three from the near chest");
  skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);
  chestBuf=world.EntityManager.GetBuffer<ContainedObjectsBuffer>(near);bag[0]=default;chestBuf[1]=Item(ObjectID.Wood,8);bag[50]=Item(ObjectID.Torch,8);skill.Tick(world,player,1);
  Check(skill.ConfirmedWork==4,"review-2 N3: a small inflow (chest 10→8 for a take of 3: the slot went down, by less than planned) is settled by the cursor output");
  (world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.None};bag[0]=Item(ObjectID.Wood,1);bag[45]=Item(ObjectID.Wood,1);
  direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(direct!=null&&direct.craft.ChestMaterials.Count==0&&direct.craft.Materials.ContainsKey(45),"a material outside the main bag (a pouch slot) counts as the server consumes the player's whole buffer");
  (world,player,bag)=Setup();AIGoals.Goal=new AIGoal{kind=GoalKind.None};direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);bag[1]=Item(ObjectID.Torch,4);skill.Tick(world,player,1);
  Check(skill.ConfirmedWork==0,"a main gain without cursor output and without a planned decrease still does not confirm");
 }
 static void LargeQuantityChecks(){
  var(world,player,bag)=Setup();bag[0]=Item(ObjectID.Wood,9999);bag[2]=Item(ObjectID.Wood,9999);
  var station=new Entity{Index=3,Version=7};
  Check(AICraft.ReadRecipe(world,player,station,ObjectID.Torch,int.MaxValue,out var huge,out _)&&huge.RequestedOutput==int.MaxValue&&huge.ExpectedOutput==9998&&huge.Calls==4999,"int.Max total with output-two recipe is safely rounded using a normal cursor batch, not overflowed or rejected");
  var goal=new AIGoal{kind=GoalKind.Craft,item=ObjectID.Torch,count=20000,startCount=0,where="station:WoodenWorkBench@2,0"};AIGoals.Goal=goal;
  var selection=new LifeSelection{Branch="craft",Item="Torch",Where=goal.where,Goal=goal,MatchesGoal=true,RequestedCount=20000};
  var direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(direct!=null&&direct.life.RequestedCount==20000&&direct.life.OfferedCount==9998,"goal 20000 survives candidate binding while only offered request is capped by normal cursor space");
  var skill=(CraftSkill)AICraft.Make(direct);Check(skill.Start(world,player,0),"large goal starts a normal production CraftSkill request");skill.Tick(world,player,0);
  var queue=world.EntityManager.GetBuffer<UIActionBuffer>(player);
  Check(queue.Length==1&&queue[0].actionData.craftActionData.amount==4999,"large goal emits one correct normal recipe request, not 20000 unsafe calls");
  bag[0]=Item(ObjectID.Wood,5000);bag[50]=Item(ObjectID.Torch,9998);skill.Tick(world,player,1);skill.Tick(world,player,10);
  Check(skill.Status==SkillStatus.Running&&skill.ConfirmedReceived==0&&queue.Length==2,"large cursor batch pending emits one stow request and no duplicate craft or false total completion");
  bag[4]=Item(ObjectID.Torch,9998);bag[50]=default;skill.Tick(world,player,11);
  Check(skill.Status==SkillStatus.Done&&skill.ConfirmedReceived==9998&&ReferenceEquals(AIGoals.Goal,goal)&&goal.count==20000,"confirmed first-batch receipt preserves total goal and goal identity");
  direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(direct!=null&&direct.life.RequestedCount==10002&&direct.craft.ExpectedOutput==9998,"actual receipt yields the second safe batch with true remaining total 10002");
  skill=(CraftSkill)AICraft.Make(direct);Check(skill.Start(world,player,12),"second production batch revalidates changed material slots");skill.Tick(world,player,12);
  bag[0]=Item(ObjectID.Wood,1);bag[50]=Item(ObjectID.Torch,9998);skill.Tick(world,player,13);bag[5]=Item(ObjectID.Torch,9998);bag[50]=default;skill.Tick(world,player,14);
  direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
  Check(skill.ConfirmedReceived==9998&&direct.life.RequestedCount==4&&direct.craft.Calls==2,"two completed production batches leave four items, not a truncated 9999 total");
  skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,15);skill.Tick(world,player,15);bag[0]=default;bag[2]=Item(ObjectID.Wood,9998);bag[50]=Item(ObjectID.Torch,4);skill.Tick(world,player,16);bag[6]=Item(ObjectID.Torch,4);bag[50]=default;skill.Tick(world,player,17);
  Check(skill.Status==SkillStatus.Done&&skill.ConfirmedReceived==4&&AICraft.MainCount(world,player,ObjectID.Torch)==20000&&AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection)==null,"all 20000 actual receipts complete the requested craft quantity without resetting total or emitting a fourth request");
 }
 static void ChoiceHeadProductionChecks(){
  var(world,player,bag)=Setup();var obs=AIObservation.Take(world,player,false);
  var selection=new LifeSelection{Branch="craft",Item="Torch",Where="station:WoodenWorkBench@2,0",RequestedCount=3};
  var craft=AICraft.ExactCandidate(world,player,obs,"",selection);
  string Head(AICandidate c){
   string mode=!string.IsNullOrEmpty(c.actionMode)?c.actionMode:c.life!=null?c.life.Mode:"";
   string item=c.itemId!=ObjectID.None?c.itemId.ToString():c.inventory!=null&&c.inventory.errandItem!=ObjectID.None?c.inventory.errandItem.ToString():"";
   return AIChoiceHead.Short(c.kind,c.key,mode,item,c.targetLabel,false,0,0);
  }
  Check(craft!=null&&Head(craft)=="제작 Torch","production AICraft.ExactCandidate produces literal head '제작 Torch'");
  var mem=new AIBase.ChestMem{id=ObjectID.Wood,tile=new int2(5,2)};
  var errTake=AIInventory.MenuCandidate(AIInventory.ErrandMove("errand_take",mem,ObjectID.Torch,-1,1,-1,default,"실행 확인 — 상자 chest:5,2에서 Torch 1개 꺼내기"));
  var errSort=AIInventory.MenuCandidate(AIInventory.ErrandMove("errand_sort",mem,ObjectID.None,-1,1,-1,default,"실행 확인 — 상자 chest:5,2 정렬"));
  var rec=new WayFail{Id=1,Reason=WayReason.Failed,Words="못 감"};
  Check(Head(errTake)=="상자 꺼내기 Torch (5,2)"&&WayNotes.LeftOut(errTake.key,rec,30f).StartsWith("상자 (5,2):"),"production ErrandMove take: head reads '상자 꺼내기 Torch (5,2)', left-out keeps '상자 (5,2)'");
  Check(Head(errSort)=="상자 정렬 (5,2)","production ErrandMove sort: head reads '상자 정렬 (5,2)'");
  var sortMove=AIInventoryBulk.Moves(world,player,"bag",Entity.Null).FirstOrDefault(m=>m.mode=="sort_bag");
  if(sortMove!=null){var sortCand=AIInventory.MenuCandidate(sortMove);Check(Head(sortCand)=="가방 정렬","production AIInventoryBulk sort_bag produces literal head '가방 정렬'");}
 }
 static void CompletedInventoryMoveNoteChecks(){
  void RunSwap(World w, AIInventoryMove m){ var a=w.EntityManager.GetBuffer<ContainedObjectsBuffer>(m.fromEntity); var b=w.EntityManager.GetBuffer<ContainedObjectsBuffer>(m.toEntity); (a[m.from],b[m.to])=(b[m.to],a[m.from]); }
  string AlertFor(GearAlertItemFact evItem, List<GearItemFact> inv){
   return AIReportGear.GearAlertField(new ReportGearFacts{
    AlertEvents=new List<GearAlertEvent>{new GearAlertEvent{Id=1,Unix=1999,Trigger=evItem.Broken?"gear_broken":"gear_worn",Items=new List<GearAlertItemFact>{evItem}}},
    Inventory=new GearInventorySnapshot{Items=inv},
    RepairStation=new RepairStationSnapshot{HasKnown=true,KnownX=0,KnownY=0},
    SlotHistory=AIMaintenance.History.Snapshot(),
   });
  }
  AIGearState.TestMaxDurability.Clear();
  AIGearState.TestMaxDurability[ObjectID.CopperMiningPick]=90;
  AIGearState.TestMaxDurability[ObjectID.CopperSword]=90;
  AIGearState.TestMaxDurability[ObjectID.CopperHelm]=100;
  try {
  // 1. store & take via real InventorySkill -> AIInventory.Completed -> AIMaintenance.NoteInventoryMove -> shared Core adapter -> GearSlotHistoryRing -> AIReportGear
  var(world,player,bag)=Setup();AIMaintenance.Reset();
  world.EntityManager.Put(player,new EquipmentCD{helmSlotIndex=40,breastSlotIndex=41,pantsSlotIndex=42,necklaceSlotIndex=43,ring1SlotIndex=44,ring2SlotIndex=45,offHandIndex=46,bagIndex=47,lanternIndex=48,pouch1Index=49});
  var chest=Chest(world,75,1,ObjectID.Wood,0);
  AIBase.Memories.Add(new AIBase.ChestMem{id=ObjectID.Chest,tile=new int2(1,0)});
  var inspectMove=new AIInventoryMove{mode="inspect",key="inspect-chest",label="inspect-chest",chest=chest};
  var isk=new InventorySkill(inspectMove);Check(isk.Start(world,player,0),"CompletedNote: inspect opens chest");isk.Tick(world,player,0);
  var box=world.EntityManager.GetBuffer<ContainedObjectsBuffer>(chest);box[1]=default;
  bag[0]=Item(ObjectID.CopperMiningPick,12);
  var storeMove=new AIInventoryMove{mode="store",key="store-pick",label="store-pick",fromEntity=player,toEntity=chest,from=0,to=0,count=1,beforeFrom=bag[0],beforeTo=box[0],chest=chest};
  var sk=new InventorySkill(storeMove);Check(sk.Start(world,player,0),"CompletedNote: store InventorySkill starts");sk.Tick(world,player,0);
  bag[0]=default;box[0]=Item(ObjectID.CopperMiningPick,12);sk.Tick(world,player,1);
  var entries=AIMaintenance.History.Snapshot().Entries;
  string storeAlert=AlertFor(
   new GearAlertItemFact{Slot=0,ItemId="CopperMiningPick",Role=GearRole.Pick,Broken=false,AmountAtEvent=12,MaxAtEvent=90,HeldAtEvent=true,DetectedSeq=0,Episode=1},
   new List<GearItemFact>{new GearItemFact{Slot=0,ItemId="CopperMiningPick",Role=GearRole.Pick,Amount=90,Max=90,Held=true}});
  Check(sk.Status==SkillStatus.Done&&entries.Count==1&&entries[0].Kind==GearSlotChangeKind.StoredToChest&&entries[0].Slot==0&&entries[0].OtherSlot==-1&&entries[0].ItemId=="CopperMiningPick"&&entries[0].Amount==12
   &&storeAlert=="캐는 도구 CopperMiningPick[슬롯 0, 손] 닳음 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 상자에 보관)",
   "CompletedNote: store records StoredToChest in ring and renders chest-stored alert: "+storeAlert);

  AIMaintenance.Reset();
  box[0]=Item(ObjectID.CopperMiningPick,90);
  var takeMove=new AIInventoryMove{mode="take",key="take-pick",label="take-pick",fromEntity=chest,toEntity=player,from=0,to=2,count=1,beforeFrom=box[0],beforeTo=bag[2],chest=chest};
  sk=new InventorySkill(takeMove);sk.Start(world,player,0);sk.Tick(world,player,0);
  box[0]=default;bag[2]=Item(ObjectID.CopperMiningPick,90);sk.Tick(world,player,1);
  entries=AIMaintenance.History.Snapshot().Entries;
  string takeAlert=AlertFor(
   new GearAlertItemFact{Slot=2,ItemId="CopperMiningPick",Role=GearRole.Pick,Broken=true,AmountAtEvent=0,MaxAtEvent=90,HeldAtEvent=false,DetectedSeq=0,Episode=1},
   new List<GearItemFact>{new GearItemFact{Slot=2,ItemId="CopperMiningPick",Role=GearRole.Pick,Amount=90,Max=90,Held=false}});
  Check(sk.Status==SkillStatus.Done&&entries.Count==1&&entries[0].Kind==GearSlotChangeKind.TakenFromChest&&entries[0].Slot==2&&entries[0].OtherSlot==-1&&entries[0].ItemId=="CopperMiningPick"&&entries[0].Amount==90
   &&takeAlert=="캐는 도구 CopperMiningPick[슬롯 2] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 상자에서 꺼낸 장비로 바뀜)",
   "CompletedNote: take records TakenFromChest in ring and renders chest-taken alert: "+takeAlert);

  // 2. hold swap (bag slot 12 -> hotbar slot 5)
  AIMaintenance.Reset();
  bag[12]=Item(ObjectID.CopperSword,90);bag[5]=Item(ObjectID.CopperMiningPick,10);
  var holdMove=new AIInventoryMove{mode="hold",key="hold-sword",label="hold-sword",fromEntity=player,toEntity=player,from=12,to=5,count=1,beforeFrom=bag[12],beforeTo=bag[5]};
  sk=new InventorySkill(holdMove);sk.Start(world,player,0);sk.Tick(world,player,0);
  RunSwap(world,holdMove);world.EntityManager.Put(player,new EquippedObjectCD{equippedSlotIndex=5,containedObject=bag[5]});sk.Tick(world,player,1);
  entries=AIMaintenance.History.Snapshot().Entries;
  string holdAlert=AlertFor(
   new GearAlertItemFact{Slot=5,ItemId="CopperMiningPick",Role=GearRole.Pick,Broken=false,AmountAtEvent=10,MaxAtEvent=90,HeldAtEvent=true,DetectedSeq=0,Episode=1},
   new List<GearItemFact>{
    new GearItemFact{Slot=5,ItemId="CopperMiningPick",Role=GearRole.Pick,Amount=90,Max=90,Held=true},
    new GearItemFact{Slot=12,ItemId="CopperMiningPick",Role=GearRole.Pick,Amount=10,Max=90,Held=false},
   });
  Check(sk.Status==SkillStatus.Done&&entries.Count==2
   &&entries[0].Kind==GearSlotChangeKind.MovedInBag&&entries[0].Slot==12&&entries[0].OtherSlot==5&&entries[0].ItemId=="CopperSword"&&entries[0].Amount==90
   &&entries[1].Kind==GearSlotChangeKind.MovedInBag&&entries[1].Slot==5&&entries[1].OtherSlot==12&&entries[1].ItemId=="CopperMiningPick"&&entries[1].Amount==10
   &&holdAlert=="캐는 도구 CopperMiningPick[슬롯 5, 손] 닳음 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 슬롯 12로 옮김(닳음(내구도 10/90, 11%)))",
   "CompletedNote: hold swap records both MovedInBag entries in ring and renders moved-slot alert: "+holdAlert);

  // 3. direct equip from chest (chest slot 0 -> helm slot 40)
  AIMaintenance.Reset();
  box[0]=Item(ObjectID.CopperHelm,100,1);bag[40]=Item(ObjectID.CopperHelm,15,0);
  var chestEquip=new AIInventoryMove{mode="equip",swap=true,destination="head",key="chest-equip",label="chest-equip",fromEntity=chest,toEntity=player,from=0,to=40,count=1,beforeFrom=box[0],beforeTo=bag[40],chest=chest};
  sk=new InventorySkill(chestEquip);sk.Start(world,player,0);sk.Tick(world,player,0);
  RunSwap(world,chestEquip);sk.Tick(world,player,1);
  entries=AIMaintenance.History.Snapshot().Entries;
  string equipAlert=AlertFor(
   new GearAlertItemFact{Slot=40,ItemId="CopperHelm",Variation=0,Role=GearRole.Armor,Broken=false,AmountAtEvent=15,MaxAtEvent=100,HeldAtEvent=false,DetectedSeq=0,Episode=1},
   new List<GearItemFact>{new GearItemFact{Slot=40,ItemId="CopperHelm",Variation=0,Role=GearRole.Armor,Amount=100,Max=100,Held=false}});
  Check(sk.Status==SkillStatus.Done&&entries.Count==2
   &&entries[0].Kind==GearSlotChangeKind.StoredToChest&&entries[0].Slot==40&&entries[0].OtherSlot==-1&&entries[0].ItemId=="CopperHelm"&&entries[0].Amount==15
   &&entries[1].Kind==GearSlotChangeKind.TakenFromChest&&entries[1].Slot==40&&entries[1].OtherSlot==-1&&entries[1].ItemId=="CopperHelm"&&entries[1].Amount==100
   &&equipAlert=="방어구 CopperHelm[슬롯 40] 닳음 감지 뒤 교체됨(지금 칸 새것(내구도 100/100); 이전 조각은 상자에 보관)",
   "CompletedNote: direct chest equip records StoredToChest+TakenFromChest in ring and renders chest-stored alert: "+equipAlert);

  // 4. drop & give
  AIMaintenance.Reset();
  bag[3]=Item(ObjectID.CopperMiningPick,0);
  var dropMove=new AIInventoryMove{mode="drop",key="drop-pick",label="drop-pick",fromEntity=player,toEntity=player,from=3,to=3,count=1,beforeFrom=bag[3],beforeTo=bag[3]};
  sk=new InventorySkill(dropMove);sk.Start(world,player,0);sk.Tick(world,player,0);
  bag[3]=default;
  var dropFloor=new Entity{Index=208,Version=1};var dfbuf=new DynamicBuffer<ContainedObjectsBuffer>();dfbuf.Add(Item(ObjectID.CopperMiningPick,0));
  world.EntityManager.PutBuffer(dropFloor,dfbuf);world.EntityManager.Put(dropFloor,new LocalTransform());
  world.EntityManager.Put(dropFloor,new PickUpItemCD{targetEntity=player,state=PickUpItemState.BlockPickupUntilReEnterStart});
  sk.Tick(world,player,1);
  entries=AIMaintenance.History.Snapshot().Entries;
  string dropAlert=AlertFor(
   new GearAlertItemFact{Slot=3,ItemId="CopperMiningPick",Role=GearRole.Pick,Broken=true,AmountAtEvent=0,MaxAtEvent=90,HeldAtEvent=false,DetectedSeq=0,Episode=1},
   new List<GearItemFact>{new GearItemFact{Slot=3,ItemId="CopperMiningPick",Role=GearRole.Pick,Amount=90,Max=90,Held=false}});
  Check(sk.Status==SkillStatus.Done&&entries.Count==1&&entries[0].Kind==GearSlotChangeKind.Dropped&&entries[0].Slot==3&&entries[0].OtherSlot==-1&&entries[0].ItemId=="CopperMiningPick"&&entries[0].Amount==0
   &&dropAlert=="캐는 도구 CopperMiningPick[슬롯 3] 부서짐 감지 뒤 교체됨(지금 칸 새것(내구도 90/90); 이전 조각은 버림/전달)",
   "CompletedNote: drop records Dropped in ring and renders dropped alert: "+dropAlert);

  AIMaintenance.Reset();
  bag[4]=Item(ObjectID.Wood,10);
  var receiver=new Entity{Index=88,Version=1};var rbuf=new DynamicBuffer<ContainedObjectsBuffer>();rbuf.Add(default);
  world.EntityManager.PutBuffer(receiver,rbuf);world.EntityManager.Put(receiver,new LocalTransform{Position=new(0.5f,0,0)});
  AITeammates.Seen.Clear();AITeammates.Seen.Add(new SeenPlayer{entity=receiver,name="Friend",pos=new(0.5f,0,0)});
  var giveMove=new AIInventoryMove{mode="give",key="give-wood",label="give-wood",fromEntity=player,toEntity=player,from=4,to=4,count=3,beforeFrom=bag[4],beforeTo=bag[4],recipient=receiver,recipientName="Friend"};
  sk=new InventorySkill(giveMove);sk.Start(world,player,0);sk.Tick(world,player,0);
  bag[4]=Item(ObjectID.Wood,7);
  var floor=new Entity{Index=209,Version=1};var fbuf=new DynamicBuffer<ContainedObjectsBuffer>();fbuf.Add(Item(ObjectID.Wood,3));
  world.EntityManager.PutBuffer(floor,fbuf);world.EntityManager.Put(floor,new LocalTransform());
  world.EntityManager.Put(floor,new PickUpItemCD{targetEntity=player,state=PickUpItemState.BlockPickupUntilReEnterStart});
  world.GetOrCreateSystemManaged<InventoryDeliverySourceObservationSystem>().TestUpdate();
  world.EntityManager.Put(floor,new PickUpItemCD{targetEntity=receiver,state=PickUpItemState.HasBeenPickedUp});
  rbuf[0]=Item(ObjectID.Wood,3);sk.Tick(world,player,1);
  fbuf[0]=default;sk.Tick(world,player,2);
  AITeammates.Seen.Clear();
  var last=AIMaintenance.NotedMoves.LastOrDefault();
  Check(sk.Status==SkillStatus.Done&&last!=null&&last.mode=="give"&&AIMaintenance.History.Count==0,
   "CompletedNote: non-durability Wood give reaches NoteInventoryMove and records zero gear history entries");

  // 5. AICraft.HotbarSlotFor forwards direct swap to AIMaintenance.NoteSwap -> shared RecordSwap -> ring -> alert
  AIMaintenance.Reset();
  bag[0]=Item(ObjectID.CopperMiningPick,15);bag[11]=Item(ObjectID.Torch,4);
  for(int i=1;i<10;i++)bag[i]=Item(ObjectID.Wood,1);
  bag[9]=Item(ObjectID.CopperHelm,20);
  int hot=AICraft.HotbarSlotFor(world,player,ObjectID.Torch,out _);
  entries=AIMaintenance.History.Snapshot().Entries;
  string swapAlert=AlertFor(
   new GearAlertItemFact{Slot=9,ItemId="CopperHelm",Role=GearRole.Armor,Broken=false,AmountAtEvent=20,MaxAtEvent=100,HeldAtEvent=false,DetectedSeq=0,Episode=1},
   new List<GearItemFact>{new GearItemFact{Slot=9,ItemId="CopperHelm",Role=GearRole.Armor,Amount=100,Max=100,Held=false}});
  Check(hot==9&&entries.Count==1&&entries[0].Kind==GearSlotChangeKind.MovedInBag&&entries[0].Slot==9&&entries[0].OtherSlot==11&&entries[0].ItemId=="CopperHelm"&&entries[0].Amount==20
   &&swapAlert=="방어구 CopperHelm[슬롯 9] 닳음 감지 뒤 교체됨(지금 칸 새것(내구도 100/100); 이전 조각은 슬롯 11로 옮김)",
   "CompletedNote: AICraft.HotbarSlotFor records direct swap via shared RecordSwap and renders alert: "+swapAlert);
  } finally { AIGearState.TestMaxDurability.Clear(); }
 }
 static void PreStowTrackingChecks(){
  var selection=new LifeSelection{Branch="craft",Item="Torch",RequestedCount=3,Where="station:WoodenWorkBench@2,0"};
  // 1. Zero-receipt stow, duplicate cursor key, changed cursor amount, and completion:
  //    both produced(0-received) and Korean cursor Facts get the suffix; cursor ExecutionObservations are removed.
  {
   var(world,player,bag)=Setup();
   var direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
   var skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);
   bag[0]=Item(ObjectID.Wood,18);bag[50]=Item(ObjectID.Torch,4);
   skill.Tick(world,player,1);
   skill.Tick(world,player,2); // duplicate key cursor:4:0 must not duplicate facts or observations
   bag[1]=Item(ObjectID.Torch,2);bag[50]=Item(ObjectID.Torch,2);
   skill.Tick(world,player,3); // changed cursor amount cursor:2:2
   bag[1]=Item(ObjectID.Torch,4);bag[50]=default;
   skill.Tick(world,player,4);
   string suffix=" (넣기 전 관측; 이후 main 수령 4 확인)";
   var cursorFacts=skill.Facts.Where(f=>f.StartsWith("커서 ",StringComparison.Ordinal)).ToList();
   Check(skill.Status==SkillStatus.Done&&skill.ConfirmedReceived==4
    &&skill.Facts.Count(f=>f.StartsWith("produced ",StringComparison.Ordinal)&&f.EndsWith(suffix,StringComparison.Ordinal))==1
    &&cursorFacts.Count==2&&cursorFacts.All(f=>f.EndsWith(suffix,StringComparison.Ordinal))
    &&!skill.ExecutionObservations.Exists(x=>x.Contains("잔류")),
    "pre-stow tracking (0-received + dup key + changed cursor): produced and both Korean cursor facts annotated, cursor exec obs removed ("+string.Join(" | ",skill.Facts)+")");
  }
  // 2. Partial receipt already present on first stow: produced fact (main received > 0) stays plain, Korean cursor fact gets suffix.
  {
   var(world,player,bag)=Setup();
   var direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
   var skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);
   bag[0]=Item(ObjectID.Wood,18);bag[1]=Item(ObjectID.Torch,2);bag[50]=Item(ObjectID.Torch,2);
   skill.Tick(world,player,1);
   bag[1]=Item(ObjectID.Torch,4);bag[50]=default;
   skill.Tick(world,player,2);
   string suffix=" (넣기 전 관측; 이후 main 수령 4 확인)";
   Check(skill.Status==SkillStatus.Done
    &&skill.Facts.Any(f=>f.StartsWith("produced ",StringComparison.Ordinal)&&f.Contains("main received 2")&&!f.Contains("넣기 전 관측"))
    &&skill.Facts.Any(f=>f.StartsWith("커서 Torch 2개 잔류, main 가방 확보 2개",StringComparison.Ordinal)&&f.EndsWith(suffix,StringComparison.Ordinal))
    &&!skill.ExecutionObservations.Exists(x=>x.Contains("잔류")),
    "pre-stow tracking (partial receipt on stow): produced fact stays plain, Korean cursor fact annotated, cursor exec obs removed");
  }
  // 3. Mixed cost-unconfirmed, 0-received pending, and cursor stow:
  //    pending and cursor exec obs are removed while ordinary cost-unconfirmed stays; pending/cost-unconfirmed Facts are not annotated.
  {
   var(world,player,bag)=Setup();
   var direct=AICraft.ExactCandidate(world,player,AIObservation.Take(world,player,false),"",selection);
   var skill=(CraftSkill)AICraft.Make(direct);skill.Start(world,player,0);skill.Tick(world,player,0);
   bag[1]=Item(ObjectID.Torch,2);
   skill.Tick(world,player,1); // cost-unconfirmed (no consumption yet)
   bag[1]=default;
   skill.Tick(world,player,4); // pending with ConfirmedReceived == 0
   bag[0]=Item(ObjectID.Wood,18);bag[50]=Item(ObjectID.Torch,4);
   skill.Tick(world,player,5); // stow + cursor:4:0
   bag[1]=Item(ObjectID.Torch,4);bag[50]=default;
   skill.Tick(world,player,6);
   string suffix=" (넣기 전 관측; 이후 main 수령 4 확인)";
   Check(skill.Status==SkillStatus.Done
    &&skill.ExecutionObservations.Exists(x=>x.Contains("실제 재료 감소 미확인"))
    &&!skill.ExecutionObservations.Exists(x=>x.Contains("잔류"))
    &&!skill.ExecutionObservations.Exists(x=>x.Contains("결과 미확인; 시간만으로"))
    &&skill.Facts.Any(f=>f.Contains("실제 재료 감소 미확인")&&!f.Contains("넣기 전 관측"))
    &&skill.Facts.Any(f=>f.Contains("결과 미확인; 시간만으로")&&!f.Contains("넣기 전 관측"))
    &&skill.Facts.Any(f=>f.StartsWith("커서 Torch 4개 잔류",StringComparison.Ordinal)&&f.EndsWith(suffix,StringComparison.Ordinal)),
    "pre-stow tracking (cost-unconfirmed + 0-received pending + cursor): pending/cursor exec obs dropped, cost-unconfirmed kept, only stow/cursor facts annotated");
  }
 }
 static void FacilityConfirmations(){
  Setup();
  AIGoals.Goal = new AIGoal { kind=GoalKind.Craft, item=ObjectID.Torch, count=1 };
  AIExperience.Confirmations.Clear();
  for(int n=0;n<3;n++){
   var sk=new RepairProbeSkill(301+n, "craft:torch", 1);
   var sel=new LifeSelection { Branch="craft", Item="Torch", Where="station:WoodenWorkBench@2,0", MatchesGoal=n!=1,
    Goal=AIGoals.Goal, GoalRevision=AIGoals.GoalRevision, RequestedCount=1, OfferedCount=1 };
   AILife.Starting(new AICandidate { kind="craft", life=sel, itemId=ObjectID.Torch },sk);
   if(n==0) AIGoals.GoalRevision++;
   AILife.Ended(sk);
   AILife.Ended(sk);
   Check(AIExperience.Confirmations.Count==(n==2?1:0),"facility success only for current matched selection, once "+n);
  }
  Check(AIExperience.Confirmations.Single()=="Torch|station:WoodenWorkBench@2,0","actual crafting station and item");
 }
 sealed class FarmFailProbeSkill : AISkill, ILifeResult
 {
  public int ConfirmedWork => 0;
  public int RequestedWork => 3;
  public int ConfirmedReceived => 0;
  public string ResultStage => "changed_tiles";
  public FarmFailProbeSkill(int run, string reason) { Run = run; Name = "씨앗 심기"; Key = "farm:plant:probe"; Status = SkillStatus.Failed; Reason = reason; }
  public override bool Start(World server, Entity player, float now) => true;
  public override BodyInput Tick(World server, Entity player, float now) => default;
 }
 static void FarmEndedSuppressionChecks(){
  void RunPair(int currentRev, LifeSelection sel, int baseRun){
   AIGoals.GoalRevision = currentRev;
   AILife.TakeExecutionFailures();
   for(int i=0;i<2;i++){
    var sk = new FarmFailProbeSkill(baseRun + i, "심을 칸 없음");
    AILife.Starting(new AICandidate { kind = "farm", key = sk.Key, life = sel }, sk);
    AILife.Ended(sk);
   }
  }
  // 1. Same-revision farm goal failure suppresses repeat reports while preserving s.Result and LifeResultFact.
  Setup();
  var farmGoal = new AIGoal { kind = GoalKind.Farm, mode = "plant", count = 3 };
  AIGoals.Goal = farmGoal;
  RunPair(20, new LifeSelection { Branch = "farm", Mode = "plant", Item = "HeartBerrySeed", MatchesGoal = true, Goal = farmGoal, GoalRevision = 20, RequestedCount = 3, OfferedCount = 3 }, 100);
  var failuresSame = AILife.TakeExecutionFailures();
  var obsSame = AILife.PeekUpperObs();
  Check(failuresSame.Count == 0 && obsSame.Result != null && obsSame.Result.Branch == "farm" && obsSame.Result.Outcome == LifeResultOutcome.AllFailed && AIReportObs.RenderLifeResult(obsSame.Result).Contains("실패"),
   "AILife.Ended farm suppression (same rev): no repeat report and the LifeResultFact (its rendered result) preserved");

  // A skill started for an older goal keeps its original binding when it ends.
  Setup();
  AIGoals.Goal = farmGoal;
  AIGoals.GoalRevision = 21;
  var oldSkill = new FarmFailProbeSkill(200, "심을 칸 없음");
  var oldSelection = new LifeSelection { Branch = "farm", Mode = "plant", Item = "HeartBerrySeed", MatchesGoal = true, Goal = farmGoal, GoalRevision = 21, RequestedCount = 3, OfferedCount = 3 };
  AILife.Starting(new AICandidate { kind = "farm", key = oldSkill.Key, life = oldSelection }, oldSkill);
  AIGoals.GoalRevision = 22;
  AILife.Ended(oldSkill);
  Check(oldSkill.ObservationGoalRevision == 21 && AILife.TakeExecutionFailures().Count == 0 && AILife.PeekUpperObs().Result == null,
   "AILife.Ended keeps the old farm result out of the current goal and the repeat queue");

  // 3. MatchesGoal == false farm failure is NOT suppressed even on the same revision.
  Setup();
  AIGoals.Goal = new AIGoal { kind = GoalKind.None };
  RunPair(23, new LifeSelection { Branch = "farm", Mode = "plant", Item = "HeartBerrySeed", MatchesGoal = false, Goal = null, GoalRevision = 23, RequestedCount = 3, OfferedCount = 3 }, 300);
  var failuresUnmatched = AILife.TakeExecutionFailures();
  var obsUnmatched = AILife.PeekUpperObs();
  Check(failuresUnmatched.Count == 1 && failuresUnmatched[0].GoalRev == 23 && failuresUnmatched[0].Run == 301 && obsUnmatched.Result != null && obsUnmatched.Result.Branch == "farm",
   "AILife.Ended farm suppression (MatchesGoal=false): one repeat report and LifeResultFact preserved");
 }
 sealed class RepairProbeSkill : AISkill, ILifeResult
 {
  public int ConfirmedWork => 1;
  public int RequestedWork => 1;
  public int ConfirmedReceived { get; }
  public string ResultStage => ConfirmedReceived > 0 ? "main 가방 수령 확인" : "repaired";
  public RepairProbeSkill(int run, string key, int received = 0) { ConfirmedReceived = received; Run = run; Name = "장비 수리"; Key = key; Status = SkillStatus.Done; }
  public override bool Start(World server, Entity player, float now) => true;
  public override BodyInput Tick(World server, Entity player, float now) => default;
 }
 // Verifies batch repair (slots and all) passes AILife.ExecuteStale for both repair and station-walk candidates across sequential pins while blocking duplicate pin runs, stale revisions, and swapped items.
 static void BatchRepairAILifeChecks()
 {
  Setup();
  var batchGoal = new AIGoal { kind = GoalKind.Maintenance, mode = "repair", count = 1, slot = -1, slots = new[] { 4, 51 }, where = "station:SalvageAndRepairStation@2,0" };
  AIGoals.Goal = batchGoal;
  AIGoals.GoalRevision = 31;
  AILife.OnGoalChanged();

  var rg = new GoalRepairState { GoalRev = AIGoals.GoalRevision, IsBatch = true };
  rg.Queue.Add(new RepairPin(4, "IronPick", 5, 11));
  rg.Queue.Add(new RepairPin(51, "CopperSword", 3, 22));

  // 1st pin (slot 4): both repair candidate and station walk candidate pass AILife.ExecuteStale.
  var sel1 = AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "repair", Item = "IronPick", Slot = 4, Where = "station:SalvageAndRepairStation@2,0" });
  sel1.OfferedCount = 1;
  var cand1 = new AICandidate { kind = "maintain", key = "maintain:repair:s4", life = sel1 };
  var walk1 = new AICandidate { kind = "dig", key = "dig:2,0:s4", life = sel1.Copy() };
  walk1.life.OfferedCount = 0;
  bool firstRepairOk = AILife.ExecuteStale(cand1) == null;
  bool firstWalkOk = AILife.ExecuteStale(walk1) == null;
  var sk1 = new RepairProbeSkill(101, cand1.key);
  AILife.Starting(cand1, sk1);
  AILife.Ended(sk1);
  bool firstRecorded = rg.RecordConfirmed(101, AIGoals.GoalRevision, repaired: true, slot: 4, itemId: "IronPick");

  // Re-running 1st pin after confirmation is rejected by AILife.ExecuteStale for both repair and walk candidates.
  bool firstRepeatBlocked = AILife.RequestSatisfied(sel1) && AILife.ExecuteStale(cand1) != null && AILife.ExecuteStale(walk1) != null;

  // 2nd pin (slot 51): passes AILife.ExecuteStale for both repair and station walk under the same count=1 batch goal.
  var sel2 = AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "repair", Item = "CopperSword", Slot = 51, Where = "station:SalvageAndRepairStation@2,0" });
  sel2.OfferedCount = 1;
  var cand2 = new AICandidate { kind = "maintain", key = "maintain:repair:s51", life = sel2 };
  var walk2 = new AICandidate { kind = "dig", key = "dig:2,0:s51", life = sel2.Copy() };
  walk2.life.OfferedCount = 0;
  bool secondRepairOk = !AILife.RequestSatisfied(sel2) && AILife.ExecuteStale(cand2) == null;
  bool secondWalkOk = AILife.ExecuteStale(walk2) == null;
  bool swappedRejected = !rg.CanRunPin(51, "IronSword", 3, 22) && rg.CanRunPin(51, "CopperSword", 3, 22);

  // Stale goal revision is still rejected by AILife.ExecuteStale.
  var staleSel = sel2.Copy();
  staleSel.GoalRevision = AIGoals.GoalRevision - 1;
  bool staleRevBlocked = AILife.ExecuteStale(new AICandidate { kind = "maintain", key = "maintain:repair:s51:old", life = staleSel }) != null;

  var sk2 = new RepairProbeSkill(102, cand2.key);
  AILife.Starting(cand2, sk2);
  AILife.Ended(sk2);
  bool secondRecorded = rg.RecordConfirmed(102, AIGoals.GoalRevision, repaired: true, slot: 51, itemId: "CopperSword");
  bool secondDupIgnored = !rg.RecordConfirmed(102, AIGoals.GoalRevision, repaired: true, slot: 51, itemId: "CopperSword");
  bool secondRepeatBlocked = AILife.RequestSatisfied(sel2) && AILife.ExecuteStale(cand2) != null;

  // all=true batch repair with identical item kind in two distinct slots separates progress keys by slot.
  var allGoal = new AIGoal { kind = GoalKind.Maintenance, mode = "repair", count = 1, slot = -1, item = ObjectID.CopperSword, all = true };
  AIGoals.Goal = allGoal;
  AIGoals.GoalRevision = 32;
  AILife.OnGoalChanged();
  var allSel1 = AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "repair", Item = "CopperSword", Slot = 4, Where = "station:SalvageAndRepairStation@2,0" });
  allSel1.OfferedCount = 1;
  var allCand1 = new AICandidate { kind = "maintain", key = "maintain:repair:all:s4", life = allSel1 };
  var allSk1 = new RepairProbeSkill(201, allCand1.key);
  AILife.Starting(allCand1, allSk1);
  AILife.Ended(allSk1);
  var allSel2 = AILife.Resolve(new LifeSelection { Branch = "maintenance", Mode = "repair", Item = "CopperSword", Slot = 51, Where = "station:SalvageAndRepairStation@2,0" });
  allSel2.OfferedCount = 1;
  var allCand2 = new AICandidate { kind = "maintain", key = "maintain:repair:all:s51", life = allSel2 };
  bool allSeparatesSameItemBySlot = AILife.ExecuteStale(allCand1) != null && AILife.ExecuteStale(allCand2) == null;

  Check(firstRepairOk && firstWalkOk && firstRecorded && firstRepeatBlocked && batchGoal.count == 1
   && secondRepairOk && secondWalkOk && swappedRejected && staleRevBlocked
   && secondRecorded && secondDupIgnored && secondRepeatBlocked
   && rg.IsCompleted && rg.DoneItems.Count == 2 && rg.RemainingSlots().Length == 0
   && allSeparatesSameItemBySlot,
   $"batch repair AILife integration: pin1={firstRepairOk && firstWalkOk && firstRecorded && firstRepeatBlocked}, pin2={secondRepairOk && secondWalkOk && secondRecorded && secondRepeatBlocked}, stale={staleRevBlocked}, swapped={swappedRejected}, allBySlot={allSeparatesSameItemBySlot}, done={rg.DoneItems.Count}, completed={rg.IsCompleted}");
 }
 static void BossStatueActivationChecks()
 {
  try
  {
   PugDatabase.Data[(int)ObjectID.RitualDagger] = new()
   {
    isStackable = false,
    initialAmount = 1,
    requiredObjectsToCraft = new() { Values = new[] { new ObjectWithAmount { objectID = ObjectID.Wood, amount = 1 } } },
   };
   PugDatabase.Data[(int)ObjectID.BirdBossScanner] = new()
   {
    isStackable = false,
    initialAmount = 1,
    requiredObjectsToCraft = new() { Values = new[] { new ObjectWithAmount { objectID = ObjectID.Wood, amount = 1 } } },
   };

   void PutBossPrefab(World w, ObjectID statueId, ObjectID crystalId, ObjectID recipeId)
   {
    var p = new Entity { Index = 1000 + (int)statueId };
    w.EntityManager.Put(p, new BossStatueCD { acceptsCrystalID = crystalId });
    w.EntityManager.Put(p, new CraftingCD { craftingType = CraftingType.BossStatue });
    var r = new DynamicBuffer<CanCraftObjectsBuffer>();
    r.Add(new() { objectID = recipeId, amount = 1 });
    w.EntityManager.PutBuffer(p, r);
   }

   Entity PutBossEntity(World w, int index, ObjectID statueId, ObjectID crystalId, ObjectID recipeId, float3 pos, bool hasCrystal, ObjectID slotItem = ObjectID.None)
   {
    var e = new Entity { Index = index, Version = 3 };
    w.EntityManager.Put(e, new ObjectDataCD { objectID = statueId });
    w.EntityManager.Put(e, new LocalTransform { Position = pos });
    w.EntityManager.Put(e, new BossStatueCD { acceptsCrystalID = crystalId, hasCrystal = hasCrystal });
    w.EntityManager.Put(e, new CraftingCD { craftingType = CraftingType.BossStatue });
    var r = new DynamicBuffer<CanCraftObjectsBuffer>();
    r.Add(new() { objectID = recipeId, amount = 1 });
    w.EntityManager.PutBuffer(e, r);
    var c = new DynamicBuffer<ContainedObjectsBuffer>();
    c.Add(slotItem == ObjectID.None ? default : Item(slotItem, 1));
    w.EntityManager.PutBuffer(e, c);
    return e;
   }

   // 1. Inactive boss statue is blocked across discovery, selection, recipe read, direct queue, approach probe, and chain open set.
   {
    var (world, player, _) = Setup();
    ResetPrefabCaches();
    AIMemory.Remembered.Clear();
    AIVision.CanSeeFn = null;
    PutBossPrefab(world, ObjectID.LarvaHiveBossStatue, ObjectID.HiveBossCrystal, ObjectID.RitualDagger);
    var statue = PutBossEntity(world, 60, ObjectID.LarvaHiveBossStatue, ObjectID.HiveBossCrystal, ObjectID.RitualDagger, new float3(2, 0, 0), hasCrystal: false);
    var obs = AIObservation.Take(world, player, false);
    var sel = new LifeSelection { Branch = "craft", Item = "RitualDagger", Where = "station:LarvaHiveBossStatue@2,0", RequestedCount = 1 };
    var goalNamed = new AIGoal { kind = GoalKind.Craft, item = ObjectID.RitualDagger, count = 1, where = "station:LarvaHiveBossStatue@2,0" };
    var goalOpen = new AIGoal { kind = GoalKind.Craft, item = ObjectID.RitualDagger, count = 1 };
    AIGoals.Goal = goalNamed;
    AIKnowledge.Kinds = new() { ObjectID.LarvaHiveBossStatue };

    bool notInView = !AICraft.StationsInView(world, player).Exists(s => s.id == ObjectID.LarvaHiveBossStatue);
    bool notInPlaces = AICraft.CraftPlaces(world, player, obs, ObjectID.RitualDagger).Count == 0;
    bool exactNull = AICraft.ExactCandidate(world, player, obs, "", sel) == null;
    bool readFail = !AICraft.ReadRecipe(world, player, statue, ObjectID.RitualDagger, 1, out _, out string readWhy) && readWhy.Contains("미활성화 보스 석상");
    bool queueFail = !AICraft.QueueCraft(world, player, statue, ObjectID.RitualDagger, 1, out string queueWhy)
     && queueWhy.Contains("미활성화 보스 석상")
     && world.EntityManager.GetBuffer<UIActionBuffer>(player).Length == 0;
    bool probeBlocked = !AICraft.EvaluateCraftApproach(world, player, obs, goalNamed, "", false, null, null, null).Eligible
     && !AICraft.EvaluateCraftApproach(world, player, obs, goalOpen, "", false, null, null, null).Eligible;
    bool prefabClosed = !AICraft.PrefabManual(world, ObjectID.LarvaHiveBossStatue)
     && !AICraft.IsBossStatueRecipesOpen(world, ObjectID.LarvaHiveBossStatue);
    var chain = AICraft.ChainInputFor(world, player);
    bool chainClosed = !chain.Open.Contains("RitualDagger") && !chain.StationRecipes.ContainsKey("LarvaHiveBossStatue");
    Check(notInView && notInPlaces && exactNull && readFail && queueFail && probeBlocked && prefabClosed && chainClosed,
     $"boss statue inactive: view={notInView}, places={notInPlaces}, exact={exactNull}, read={readFail}({readWhy}), queue={queueFail}({queueWhy}), probe={probeBlocked}, prefab={prefabClosed}, chain={chainClosed}");

    // 2a. Activating via BossStatueCD.hasCrystal immediately opens all crafting paths without clearing caches.
    world.EntityManager.Put(statue, new BossStatueCD { acceptsCrystalID = ObjectID.HiveBossCrystal, hasCrystal = true });
    bool activeInView = AICraft.StationsInView(world, player).Exists(s => s.entity == statue);
    bool activePlaces = AICraft.CraftPlaces(world, player, obs, ObjectID.RitualDagger).Exists(x => x.usable && x.id == "station:LarvaHiveBossStatue@2,0");
    var activeCand = AICraft.ExactCandidate(world, player, obs, "", sel);
    bool activeRead = AICraft.ReadRecipe(world, player, statue, ObjectID.RitualDagger, 1, out _, out _);
    bool activePrefab = AICraft.PrefabManual(world, ObjectID.LarvaHiveBossStatue) && AICraft.IsBossStatueRecipesOpen(world, ObjectID.LarvaHiveBossStatue);
    bool activeChain = AICraft.ChainInputFor(world, player).Open.Contains("RitualDagger");
    var activeSkill = activeCand != null ? (CraftSkill)AICraft.Make(activeCand) : null;
    bool activeSkillOk = activeSkill != null && activeSkill.Start(world, player, 0);
    if (activeSkillOk) activeSkill.Tick(world, player, 0);
    var activeQueue = world.EntityManager.GetBuffer<UIActionBuffer>(player);
    bool activeQueued = activeQueue.Length == 1 && activeQueue[0].actionData.craftActionData.craftingEntity == statue && activeQueue[0].actionData.craftActionData.objectId == ObjectID.RitualDagger;
    bool activeDirectQueue = AICraft.QueueCraft(world, player, statue, ObjectID.RitualDagger, 1, out _);
    Check(activeInView && activePlaces && activeCand != null && activeRead && activePrefab && activeChain && activeSkillOk && activeQueued && activeDirectQueue,
     $"boss statue active (hasCrystal=true): view={activeInView}, places={activePlaces}, exact={activeCand != null}, read={activeRead}, prefab={activePrefab}, chain={activeChain}, skill={activeSkillOk && activeQueued}, queue={activeDirectQueue}");
   }

   // 2b. Activating via ContainedObjectsBuffer crystal insertion (before hasCrystal flips) matches UI immediately.
   {
    var (world, player, _) = Setup();
    ResetPrefabCaches();
    PutBossPrefab(world, ObjectID.LarvaHiveBossStatue, ObjectID.HiveBossCrystal, ObjectID.RitualDagger);
    var statue = PutBossEntity(world, 61, ObjectID.LarvaHiveBossStatue, ObjectID.HiveBossCrystal, ObjectID.RitualDagger, new float3(2, 0, 0), hasCrystal: false, slotItem: ObjectID.HiveBossCrystal);
    var obs = AIObservation.Take(world, player, false);
    var sel = new LifeSelection { Branch = "craft", Item = "RitualDagger", Where = "station:LarvaHiveBossStatue@2,0", RequestedCount = 1 };
    AIGoals.Goal = new AIGoal { kind = GoalKind.None };
    bool slotView = AICraft.StationsInView(world, player).Exists(s => s.entity == statue);
    bool slotPlaces = AICraft.CraftPlaces(world, player, obs, ObjectID.RitualDagger).Exists(x => x.usable && x.id == "station:LarvaHiveBossStatue@2,0");
    var slotCand = AICraft.ExactCandidate(world, player, obs, "", sel);
    bool slotRead = AICraft.ReadRecipe(world, player, statue, ObjectID.RitualDagger, 1, out _, out _);
    var slotSkill = slotCand != null ? (CraftSkill)AICraft.Make(slotCand) : null;
    bool slotSkillOk = slotSkill != null && slotSkill.Start(world, player, 0);
    if (slotSkillOk) slotSkill.Tick(world, player, 0);
    bool slotQueued = world.EntityManager.GetBuffer<UIActionBuffer>(player).Length == 1;
    bool slotDirectQueue = AICraft.QueueCraft(world, player, statue, ObjectID.RitualDagger, 1, out _);
    Check(slotView && slotPlaces && slotCand != null && slotRead && slotSkillOk && slotQueued && slotDirectQueue,
     $"boss statue active (crystal in slot): view={slotView}, places={slotPlaces}, exact={slotCand != null}, read={slotRead}, skill={slotSkillOk && slotQueued}, queue={slotDirectQueue}");
   }

   // 2c. Non-empty slot 1 with empty slot 0 does not activate a boss statue.
   {
    var (world, _, _) = Setup();
    ResetPrefabCaches();
    var statue = PutBossEntity(world, 64, ObjectID.LarvaHiveBossStatue, ObjectID.HiveBossCrystal, ObjectID.RitualDagger, new float3(2, 0, 0), hasCrystal: false);
    var buf = world.EntityManager.GetBuffer<ContainedObjectsBuffer>(statue);
    buf.Add(Item(ObjectID.HiveBossCrystal, 1));
    bool slot1OnlyInactive = !AICraft.IsBossStatueActivated(world, statue);
    Check(slot1OnlyInactive, $"boss statue slot 0 empty / slot 1 occupied remains inactive: inactive={slot1OnlyInactive}");
   }

   // 3. Out-of-view remembered boss statue: blocked while inactive, usable once activated in ECS, conservative false when missing.
   {
    var (world, player, _) = Setup();
    ResetPrefabCaches();
    AIVision.CanSeeFn = (_, _) => false;
    PutBossPrefab(world, ObjectID.LarvaHiveBossStatue, ObjectID.HiveBossCrystal, ObjectID.RitualDagger);
    var statue = PutBossEntity(world, 62, ObjectID.LarvaHiveBossStatue, ObjectID.HiveBossCrystal, ObjectID.RitualDagger, new float3(8, 0, 5), hasCrystal: false);
    AIBase.Memories.Clear();
    var nearChest = new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(8, 6), openedUnix = 1 };
    nearChest.items[ObjectID.Wood] = 5;
    AIBase.Memories.Add(nearChest);
    AIMemory.Remembered.Clear();
    AIMemory.Remembered.Add(new AIMemory.Station { id = ObjectID.LarvaHiveBossStatue, tile = new int2(8, 5) });
    AIKnowledge.Kinds = new() { ObjectID.LarvaHiveBossStatue };
    var obs = AIObservation.Take(world, player, false);
    var sel = new LifeSelection { Branch = "craft", Item = "RitualDagger", Where = "station:LarvaHiveBossStatue@8,5", RequestedCount = 1 };
    var goalNamed = new AIGoal { kind = GoalKind.Craft, item = ObjectID.RitualDagger, count = 1, where = "station:LarvaHiveBossStatue@8,5" };
    var goalOpen = new AIGoal { kind = GoalKind.Craft, item = ObjectID.RitualDagger, count = 1 };
    AIGoals.Goal = goalNamed;

    bool remPlacesOff = AICraft.CraftPlaces(world, player, obs, ObjectID.RitualDagger).Count == 0;
    bool remExactOff = AICraft.ExactCandidate(world, player, obs, "", sel) == null && AICraft.LastExactWhy.Contains("미활성화 보스 석상");
    bool remProbeOff = !AICraft.EvaluateCraftApproach(world, player, obs, goalNamed, "", false, null, null, null).Eligible
     && !AICraft.EvaluateCraftApproach(world, player, obs, goalOpen, "", false, null, null, null).Eligible;
    bool remListOff = AICraft.RememberedStationsFor(world, player, ObjectID.RitualDagger).Count == 0;
    bool remOneOff = !AICraft.RememberedStationFor(world, player, ObjectID.RitualDagger).HasValue;
    bool remChainOff = !AICraft.ChainInputFor(world, player).Open.Contains("RitualDagger");
    bool activeAtOff = !AICraft.IsActiveBossStatueAt(world, ObjectID.LarvaHiveBossStatue, new int2(8, 5));
    var ritualMats = AICraft.Materials(world, player, ObjectID.RitualDagger, 1);
    bool hasRealCost = ritualMats.Count == 1 && ritualMats[0].id == ObjectID.Wood && ritualMats[0].need == 1;
    bool lockedWhenOff = AICraft.IsLockedByInactiveBossStatue(world, player, ObjectID.RitualDagger)
     && !AICraft.IsLockedByInactiveBossStatue(world, player, ObjectID.Torch)
     && !AICraft.IsLockedByInactiveBossStatue(world, player, ObjectID.BirdBossScanner);
    Check(remPlacesOff && remExactOff && remProbeOff && remListOff && remOneOff && remChainOff && activeAtOff && hasRealCost && lockedWhenOff,
     $"remembered boss statue inactive: places={remPlacesOff}, exact={remExactOff}({AICraft.LastExactWhy}), probe={remProbeOff}, list={remListOff}, one={remOneOff}, chain={remChainOff}, activeAtOff={activeAtOff}, cost={hasRealCost}, locked={lockedWhenOff}");

    // Activated entity out of view
    world.EntityManager.Put(statue, new BossStatueCD { acceptsCrystalID = ObjectID.HiveBossCrystal, hasCrystal = true });
    bool remPlacesOn = AICraft.CraftPlaces(world, player, obs, ObjectID.RitualDagger).Exists(x => x.usable && x.id == "station:LarvaHiveBossStatue@8,5");
    var remWalk = AICraft.ExactCandidate(world, player, obs, "", sel);
    bool remExactOn = remWalk != null && remWalk.craftWalk == CraftRole.CheckWalk;
    bool remProbeOn = AICraft.EvaluateCraftApproach(world, player, obs, goalNamed, "", false, null, null, null).Eligible
     && AICraft.EvaluateCraftApproach(world, player, obs, goalOpen, "", false, null, null, null).Eligible;
    bool remListOn = AICraft.RememberedStationsFor(world, player, ObjectID.RitualDagger).Count == 1;
    bool remOneOn = AICraft.RememberedStationFor(world, player, ObjectID.RitualDagger).HasValue;
    bool remChainOn = AICraft.ChainInputFor(world, player).Open.Contains("RitualDagger");
    bool activeAtOn = AICraft.IsActiveBossStatueAt(world, ObjectID.LarvaHiveBossStatue, new int2(8, 5))
     && !AICraft.IsActiveBossStatueAt(world, ObjectID.LarvaHiveBossStatue, new int2(9, 5));
    bool unlockedWhenOn = !AICraft.IsLockedByInactiveBossStatue(world, player, ObjectID.RitualDagger);
    Check(remPlacesOn && remExactOn && remProbeOn && remListOn && remOneOn && remChainOn && activeAtOn && unlockedWhenOn,
     $"remembered boss statue active out of view: places={remPlacesOn}, exact={remExactOn}, probe={remProbeOn}, list={remListOn}, one={remOneOn}, chain={remChainOn}, activeAtOn={activeAtOn}, unlocked={unlockedWhenOn}");

    // Missing entity remains conservatively closed
    world.EntityManager.Remove(statue);
    bool missingClosed = !AICraft.IsBossStatueRecipesOpen(world, ObjectID.LarvaHiveBossStatue)
     && !AICraft.RememberedStationFor(world, player, ObjectID.RitualDagger).HasValue
     && !AICraft.IsActiveBossStatueAt(world, ObjectID.LarvaHiveBossStatue, new int2(8, 5));
    Check(missingClosed, $"missing boss statue stays conservatively closed: closed={missingClosed}");
   }

   // 4. Mid/late biome boss statue (BiomeBossStatue without BossStatueCD) is not gated.
   {
    var (world, player, _) = Setup();
    ResetPrefabCaches();
    AIVision.CanSeeFn = null;
    var naturePrefab = new Entity { Index = 1000 + (int)ObjectID.NatureBossStatue };
    world.EntityManager.Put(naturePrefab, new CraftingCD { craftingType = CraftingType.BiomeBossStatue });
    var npr = new DynamicBuffer<CanCraftObjectsBuffer>();
    npr.Add(new() { objectID = ObjectID.BirdBossScanner, amount = 1 });
    world.EntityManager.PutBuffer(naturePrefab, npr);
    var nature = new Entity { Index = 63, Version = 1 };
    world.EntityManager.Put(nature, new ObjectDataCD { objectID = ObjectID.NatureBossStatue });
    world.EntityManager.Put(nature, new LocalTransform { Position = new float3(2, 0, 0) });
    world.EntityManager.Put(nature, new CraftingCD { craftingType = CraftingType.BiomeBossStatue });
    var nr = new DynamicBuffer<CanCraftObjectsBuffer>();
    nr.Add(new() { objectID = ObjectID.BirdBossScanner, amount = 1 });
    world.EntityManager.PutBuffer(nature, nr);
    AIKnowledge.Kinds = new() { ObjectID.NatureBossStatue };

    bool biomeInView = AICraft.StationsInView(world, player).Exists(s => s.entity == nature);
    bool biomeRead = AICraft.ReadRecipe(world, player, nature, ObjectID.BirdBossScanner, 1, out _, out _);
    bool biomePrefab = AICraft.PrefabManual(world, ObjectID.NatureBossStatue)
     && AICraft.IsBossStatueRecipesOpen(world, ObjectID.NatureBossStatue);
    bool biomeQueue = AICraft.QueueCraft(world, player, nature, ObjectID.BirdBossScanner, 1, out _);
    bool biomeChain = AICraft.ChainInputFor(world, player).Open.Contains("BirdBossScanner");
    bool biomeUnlocked = !AICraft.IsLockedByInactiveBossStatue(world, player, ObjectID.BirdBossScanner);
    Check(biomeInView && biomeRead && biomePrefab && biomeQueue && biomeChain && biomeUnlocked,
     $"biome boss statue not gated: view={biomeInView}, read={biomeRead}, prefab={biomePrefab}, queue={biomeQueue}, chain={biomeChain}, unlocked={biomeUnlocked}");
   }
  }
  finally
  {
   AIVision.CanSeeFn = null;
   AIMemory.Remembered.Clear();
   AIBase.Memories.Clear();
   AIKnowledge.Kinds = new() { ObjectID.WoodenWorkBench };
   AIGoals.Goal = new AIGoal { kind = GoalKind.None };
   ResetPrefabCaches();
  }
 }
}
