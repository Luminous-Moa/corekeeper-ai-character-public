using System;
using System.Linq;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
public static class Program
{
 static int passed;
 static void Check(bool value,string name){if(!value)throw new Exception(name);passed++;Console.WriteLine("PASS "+name);}
 static ContainedObjectsBuffer Item(ObjectID id,int n,int v=0)=>new ContainedObjectsBuffer{objectData=new ObjectDataCD{objectID=id,amount=n,variation=v}};
 sealed class Scene
 {
  public World W=new World();public Entity Player,Pot1,Pot2;public AIObservation O;
  public Scene()
  {
   AICook.Clock=()=>DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();AIAgent.Cur=new AIAgent();AIAgent.All=new System.Collections.Generic.List<AIAgent>{AIAgent.Cur};AIShare.Reset();AICraft.Requests.Clear();AICraft.CreatedItems.Clear();AICraft.Refuse=false;AICraft.NextTick=1u;AICraft.SettledTick=0u;AIVision.Visible=true;PugDatabase.Prefabs.Clear();PugDatabase.Infos.Clear();AIFood.Bag.Clear();AIBody.Current=null;UnityEngine.Random.value=0.99f;
   var em=W.EntityManager;var bank=em.New();em.Set(bank,new PugDatabase.DatabaseBankCD());
   foreach(ObjectID id in new[]{ObjectID.Mushroom,ObjectID.Root,ObjectID.Berry,ObjectID.CookedSoup,ObjectID.CookingPot})
   {
    var p=em.New();PugDatabase.Prefabs[id]=p;
    if(id==ObjectID.CookedSoup)em.Set(p,new CookedFoodCD());
    else if(id!=ObjectID.CookingPot)em.Set(p,new CookingIngredientCD{turnsIntoFood=ObjectID.CookedSoup});
    em.Buffer(p,new GivesConditionsWhenConsumedBuffer{conditionDataContainer=new ConditionDataContainer{conditionData=new ConditionData{conditionID=ConditionID.HungerAddition,value=id==ObjectID.Root?40:5},conditionDataWhenCooked=new ConditionData{conditionID=ConditionID.HungerAddition,value=10}}});
   }
   Player=em.New();em.Set(Player,new LocalTransform{Position=new float3(0,0,0)});em.Set(Player,new CraftingCD{craftingType=CraftingType.Other,outputSlotIndex=10});
   var bag=em.Buffer<ContainedObjectsBuffer>(Player);for(int i=0;i<11;i++)bag.Add(default);
   bag[0]=Item(ObjectID.Mushroom,10,2);bag[1]=Item(ObjectID.Root,10,7);bag[2]=Item(ObjectID.Berry,10);
   em.Buffer(Player,new InventoryBuffer{startIndex=0,size=10});
   Pot1=Pot(1);Pot2=Pot(2);O=new AIObservation{pos=AIBody.Pos(W,Player)};
  }
  public Entity Pot(int x,int z=0){var em=W.EntityManager;var p=em.New();em.Set(p,new LocalTransform{Position=new float3(x,0,z)});em.Set(p,new ObjectDataCD{objectID=ObjectID.CookingPot});em.Set(p,new CraftingCD{craftingType=CraftingType.Cooking,outputSlotIndex=2});em.Buffer<ContainedObjectsBuffer>(p,default,default,default);em.Buffer(p,new InventoryBuffer{startIndex=0,size=3});AICook.NotePlaced(W,p);return p;}
  // 솥 공용: what this member put into a pot (the put record a confirmed put leaves), for pots the test fills by hand
  public void Mine(Entity pot,ObjectID a=ObjectID.Root,int va=7,ObjectID b=ObjectID.Mushroom,int vb=2,int dishVar=702){var t=AIBody.TileOf(W.EntityManager.GetComponentData<LocalTransform>(pot).Position);var x=new AICook.Selection{Mode="put",Tile=t,PotId=ObjectID.CookingPot,A=a,VarA=va,B=b,VarB=vb,Output=ObjectID.CookedSoup,OutputVariation=dishVar};AICook.NotePutting(x);AICook.NoteInserted(x);}
  public LifeSelection Select(string mode="put",int n=4,string item="Root#v7",string second="Mushroom#v2",bool first=false)=>new LifeSelection{Branch="cook",Mode=mode,Item=item,Second=second,Where=first?"pot:CookingPot@1,0":"pot:CookingPot@2,0",RequestedCount=n,MatchesGoal=true};
  public AICandidate Candidate(LifeSelection s)=>AICook.ExactCandidate(W,Player,O,"",s);
  public CookSkill Skill(AICandidate c){var skill=(CookSkill)AICook.Make(c);Check(skill.Key==c.key,"candidate and skill key match");Check(skill.Start(W,Player,0),"selected skill starts");return skill;}
  // Game input-consumer adapter: moves only the queued exact source/amount, optionally simulating partial consumption.
  public MoveRequest Consume(int limit=int.MaxValue,bool cursor=false)
  {
   var r=AICraft.Requests.Dequeue();var from=W.EntityManager.GetBuffer<ContainedObjectsBuffer>(r.From);var to=W.EntityManager.GetBuffer<ContainedObjectsBuffer>(r.To);var x=from[r.FromSlot];int target=r.ToSlot;
   if(r.Tick>AICraft.SettledTick)AICraft.SettledTick=r.Tick;
   if(x.objectID==ObjectID.None||x.amount<=0)return r;
   if(target<0){target=cursor?r.Cursor:Enumerable.Range(0,AIInventory.MainEnd(W,r.To)).First(i=>to[i].objectID==ObjectID.None||AIInventory.Identity(to[i],x));}
   int n=Math.Min(Math.Min(limit,r.N),x.amount);var dest=to[target];to[target]=Item(x.objectID,(dest.objectID==ObjectID.None?0:dest.amount)+n,x.variation);from[r.FromSlot]=x.amount==n?default:Item(x.objectID,x.amount-n,x.variation);return r;
  }
  public void SettleQueued(){if(AICraft.NextTick>1u&&AICraft.NextTick-1u>AICraft.SettledTick)AICraft.SettledTick=AICraft.NextTick-1u;}
 }
 public static void Main()
 {
  var s=new Scene();
  CookedFoodCD.PredictReads=0;
  var c=s.Candidate(s.Select());Check(c!=null&&c.entity==s.Pot2,"non-BestPair ingredients and second known pot selectable");
  Check(CookedFoodCD.PredictReads==1,"the exact put evaluates only its own ingredient pair's prediction ("+CookedFoodCD.PredictReads+")");
  var pair=AICook.Predict(s.W,ObjectID.Root,ObjectID.Mushroom);Check(pair!=null&&!pair.better,"valid pair below raw hunger is valid");
  var swapped=s.Candidate(s.Select(item:"Mushroom#v2",second:"Root#v7"));Check(swapped.key!=c.key,"ingredient order and variation included in identity");
  Check(s.Candidate(s.Select(n:12)).itemCount==10,"twelve requested with ten available offers all ten in one batch");
  Check(s.Candidate(s.Select(n:0)).itemCount==5,"omitted count defaults to five-pair batch");
  var a=s.Candidate(s.Select(item:"Mushroom#v2",second:"Mushroom#v2",n:9));Check(a.itemCount==5,"same ingredient consumes twice per pair");
  var bag=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);bag[0]=Item(ObjectID.Mushroom,20,2);a=s.Candidate(s.Select(item:"Mushroom#v2",second:"Mushroom#v2",n:9));Check(a.itemCount==9,"same ingredient explicit count nine with twenty in bag offers nine");
  bag[0]=Item(ObjectID.Mushroom,6,2);a=s.Candidate(s.Select(item:"Mushroom#v2",second:"Mushroom#v2",n:9));Check(a.itemCount==3,"same ingredient available amount divided by two");
  bag[0]=Item(ObjectID.Mushroom,10,2);c=s.Candidate(s.Select());bag[1]=Item(ObjectID.Root,9,7);Check(AICook.Stale(s.W,s.Player,c)!=null,"changed source amount rejects stale execution");
  s=new Scene();c=s.Candidate(s.Select());s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[0]=Item(ObjectID.Berry,1);Check(AICook.Stale(s.W,s.Player,c)!=null,"changed pot slot rejects stale execution");
  s=new Scene();c=s.Candidate(s.Select());s.W.EntityManager.Set(s.Pot2,new LocalTransform{Position=new float3(1,0,0)});Check(AICook.Stale(s.W,s.Player,c)!=null,"same pot entity moved to another owned tile is stale");
  s=new Scene();c=s.Candidate(s.Select());var skill=s.Skill(c);skill.Tick(s.W,s.Player,0);Check(AICraft.Requests.Count==1,"only first input queued initially");s.Consume(2);skill.Tick(s.W,s.Player,.1f);Check(AICraft.Requests.Peek().N==2,"partial first input constrains second request");s.Consume();skill.Tick(s.W,s.Player,.2f);Check(skill.ConfirmedWork==2&&skill.ConfirmedReceived==0&&skill.ResultStage=="inserted","partial put confirms two inserted pairs, zero food received");
  Check(AIFacilityAct.CookConfirmed("put",skill)&&!AIFacilityAct.CookConfirmed("take",skill),"only inserted work is credited");
  Check(skill.Facts.Any(x=>x.Contains("이번 미확인 2")),"partial quantity shortfall recorded");
  s=new Scene();c=s.Candidate(s.Select());skill=s.Skill(c);skill.Tick(s.W,s.Player,0);s.Consume();skill.Tick(s.W,s.Player,.1f);s.Consume(2);skill.Tick(s.W,s.Player,.2f);Check(skill.ConfirmedWork==2,"partial second input does not claim full first input amount");
  s=new Scene();c=s.Candidate(s.Select());skill=s.Skill(c);skill.Tick(s.W,s.Player,0);s.Consume();skill.Tick(s.W,s.Player,.1f);s.Consume();var pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[0]=Item(ObjectID.Root,2,7);pot[1]=Item(ObjectID.Mushroom,2,2);pot[2]=Item(c.cook.Output,2,c.cook.OutputVariation);skill.Tick(s.W,s.Player,.2f);Check(skill.ConfirmedWork==4&&skill.ConfirmedReceived==0,"consumed inputs and output growth corroborate automatic production without food receipt");
  s=new Scene();pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[0]=Item(ObjectID.Root,4,7);s.Mine(s.Pot2);c=s.Candidate(s.Select("fill",4,"Mushroom#v2",""));skill=s.Skill(c);skill.Tick(s.W,s.Player,0);skill.Tick(s.W,s.Player,3);skill.Tick(s.W,s.Player,6);Check(AICraft.Requests.Count==1&&skill.ConfirmedWork==0,"unconfirmed fill is not retransmitted or declared successful");s.Consume(2);skill.Tick(s.W,s.Player,7);Check(skill.ConfirmedWork==2&&skill.ConfirmedReceived==0,"fill reports actual inserted pairs separately");
  s=new Scene();pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[2]=Item(ObjectID.CookedSoup,5,302);c=s.Candidate(s.Select("take",2,"CookedSoup#v302",""));Check(c!=null&&c.itemCount==2,"take offers requested dishes only");skill=s.Skill(c);skill.Tick(s.W,s.Player,0);var moved=s.Consume();Check(moved.N==2&&pot[2].amount==3,"normal take UI boundary receives two and leaves three in pot");skill.Tick(s.W,s.Player,.1f);Check(skill.ConfirmedReceived==2&&skill.ResultStage=="received","take confirms exact variant main inventory gain");
  Check(AIFacilityAct.CookConfirmed("take",skill)&&!AIFacilityAct.CookConfirmed("clear",skill),"received dish, never clear");
  s=new Scene();pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[2]=Item(ObjectID.CookedSoup,5,302);c=s.Candidate(s.Select("take",2,"CookedSoup#v302",""));skill=s.Skill(c);skill.Tick(s.W,s.Player,0);s.Consume();pot[2]=Item(ObjectID.CookedSoup,5,302);skill.Tick(s.W,s.Player,.1f);Check(skill.ConfirmedReceived==2,"concurrent pot production does not hide actual main inventory receipt");
  s=new Scene();pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[2]=Item(ObjectID.CookedSoup,5,302);c=s.Candidate(s.Select("take",2,"CookedSoup#v302",""));skill=s.Skill(c);skill.Tick(s.W,s.Player,0);s.Consume(cursor:true);skill.Tick(s.W,s.Player,.1f);Check(skill.ConfirmedReceived==0&&skill.Status==SkillStatus.Running,"cursor-only output is not main inventory receipt");
  Check(!AIFacilityAct.CookConfirmed("take",skill),"cursor residue is not a successful take");
  s=new Scene();pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[2]=Item(ObjectID.CookedSoup,5,302);c=s.Candidate(s.Select("take",2,"CookedSoup#v302",""));pot[2]=Item(ObjectID.CookedSoup,5,301);Check(AICook.Stale(s.W,s.Player,c)!=null,"changed output variation rejects old take");
  s=new Scene();bag=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);bag[0]=Item(ObjectID.Mushroom,1,2);bag[3]=Item(ObjectID.Mushroom,1,2);
  c=s.Candidate(s.Select(n:1,item:"Mushroom#v2",second:"Mushroom#v2"));Check(c!=null&&c.itemCount==1&&c.cook.SlotA!=c.cook.SlotB,"same ingredient one plus one binds distinct exact source slots");skill=s.Skill(c);skill.Tick(s.W,s.Player,0);s.Consume();skill.Tick(s.W,s.Player,.1f);s.Consume();skill.Tick(s.W,s.Player,.2f);Check(skill.ConfirmedWork==1&&skill.ConfirmedReceived==0&&AICook.MainCount(s.W,s.Player,ObjectID.Mushroom,2)==0,"same ingredient split sources execute and confirm exactly one pair");
  s=new Scene();bag=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);bag[0]=Item(ObjectID.Mushroom,2,2);bag[3]=Item(ObjectID.Mushroom,2,2);bag[4]=Item(ObjectID.Mushroom,2,2);bag[5]=Item(ObjectID.Mushroom,2,2);
  c=s.Candidate(s.Select(n:4,item:"Mushroom#v2",second:"Mushroom#v2"));Check(c!=null&&c.itemCount==2&&c.cook.SlotA!=c.cook.SlotB,"whole split-stock availability is separate from exact-source execution batch");
  bag[c.cook.SlotB]=Item(ObjectID.Mushroom,2,3);Check(AICook.Stale(s.W,s.Player,c)!=null,"changed second split source variation rejects selected execution");
  s=new Scene();bag=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);bag[0]=Item(ObjectID.Mushroom,1,2);bag[3]=Item(ObjectID.Mushroom,1,2);pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[0]=Item(ObjectID.Root,2,7);s.Mine(s.Pot2);c=s.Candidate(s.Select("fill",2,"Mushroom#v2",""));Check(c!=null&&c.itemCount==1,"fill split-stock availability does not report a false material shortage");
  s=new Scene();bag=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);for(int i=0;i<bag.Count;i++)bag[i]=default;bag[0]=Item(ObjectID.Mushroom,1,2);pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[0]=Item(ObjectID.Root,1,7);s.Mine(s.Pot2);Check(AICook.CanCook(s.W,s.Player)==null,"current partial pot remains reachable before remembered busy status refreshes");
  s=new Scene();AIVision.Visible=false;c=s.Candidate(s.Select());Check(c!=null&&c.kind=="dig"&&c.cook==null,"screen-out memory offers approach only without current buffer execution");
  // 2026-11-08 gap M3: asymmetric pots (input0 empty, input1 holding an ingredient), clearing an input, topping up.
  AIVision.Visible=true;
  s=new Scene();pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[1]=Item(ObjectID.Root,3,7);
  Check(s.Candidate(s.Select("put",3))==null,"asymmetric pot nobody known put in (stalled): no put");
  s.Mine(s.Pot2,ObjectID.Mushroom,2,ObjectID.Root,7);
  Check(s.Candidate(s.Select("put",3))==null,"asymmetric pot still refuses a two-slot put");
  c=s.Candidate(s.Select("fill",4,"Mushroom#v2",""));Check(c!=null&&c.cook.TargetSlot==0&&c.itemCount==3,"input1-only pot offers fill of empty input0 up to the input1 count");
  skill=s.Skill(c);skill.Tick(s.W,s.Player,0);moved=s.Consume();Check(moved.ToSlot==0&&pot[0].objectID==ObjectID.Mushroom&&pot[0].amount==3,"fill request moves the exact source into input0");skill.Tick(s.W,s.Player,.1f);Check(skill.ConfirmedWork==3&&skill.ConfirmedReceived==0&&skill.ResultStage=="inserted","input0 fill confirms the actual inserted amount, no food receipt");
  s=new Scene();pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[1]=Item(ObjectID.Root,3,7);s.Mine(s.Pot2,ObjectID.Mushroom,2,ObjectID.Root,7);
  Check(s.Candidate(s.Select("clear",0,"slot0",""))==null,"clearing an empty input is not offered");
  c=s.Candidate(s.Select("clear",0,"slot1",""));Check(c!=null&&c.cook.TargetSlot==1&&c.itemCount==3&&c.itemId==ObjectID.Root,"clear input1 offers the whole leftover back to the bag");
  int rootBefore=AICook.MainCount(s.W,s.Player,ObjectID.Root,7);skill=s.Skill(c);skill.Tick(s.W,s.Player,0);moved=s.Consume();Check(moved.From==s.Pot2&&moved.FromSlot==1&&moved.To==s.Player,"clear uses the normal pot-to-bag move from input1");
  skill.Tick(s.W,s.Player,.1f);Check(skill.ConfirmedReceived==3&&AICook.MainCount(s.W,s.Player,ObjectID.Root,7)==rootBefore+3&&pot[1].objectID==ObjectID.None,"clear confirms the bag gain and the emptied input");
  s=new Scene();pot=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);pot[0]=Item(ObjectID.Root,2,7);pot[1]=Item(ObjectID.Mushroom,2,2);s.Mine(s.Pot2);
  c=s.Candidate(s.Select("fill",8,"Root#v7",""));Check(c!=null&&c.cook.TargetSlot==0&&c.itemCount==8,"explicit fill count above five is not capped at five");
  c=s.Candidate(s.Select("fill",3,"Root#v7",""));Check(c!=null&&c.cook.TargetSlot==0&&c.itemCount==3,"cooking pot offers a top-up of the input already holding that ingredient");
  Check(s.Candidate(s.Select("fill",3,"Berry",""))==null,"top-up refuses an ingredient that is in neither input");
  skill=s.Skill(c);skill.Tick(s.W,s.Player,0);s.Consume();pot[0]=Item(ObjectID.Root,4,7);pot[1]=Item(ObjectID.Mushroom,1,2);pot[2]=Item(c.cook.Output,1,c.cook.OutputVariation);skill.Tick(s.W,s.Player,.1f);Check(skill.ConfirmedWork==3,"top-up counts the added amount through concurrent automatic production");
  // review 고칠 것-2 (2026-11-08): a cook step with a mode ends only by the explicit count (AILife.ExplicitDone), never by the
  // pot-management observation; a step without a mode keeps that observation (production AICook.GoalDone)
  AIBody.Current=null;AIBrain.Goal=new AIGoal{kind=GoalKind.Cook,mode="put",count=8};AILife.ExplicitResult=false;int calls=AILife.ExplicitCalls;
  Check(!AICook.GoalDone(s.W,s.Player,out string cookNote)&&AILife.ExplicitCalls==calls+1,"cook put 8 is not done at start (count not met), whatever the pot shows");
  AILife.ExplicitResult=true;Check(AICook.GoalDone(s.W,s.Player,out cookNote)&&cookNote.Contains("요리")&&!cookNote.Contains("??"),"cook put 8 is done when the confirmed work meets the count (readable completion text)");
  AILife.ExplicitResult=false;AIBrain.Goal=new AIGoal{kind=GoalKind.Cook,mode="",count=1};calls=AILife.ExplicitCalls;
  bool modeless=AICook.GoalDone(s.W,s.Player,out cookNote);Check(AILife.ExplicitCalls==calls&&(!modeless||!cookNote.Contains("??")),"a cook step without a mode keeps the pot observation (no explicit-count call, readable text)");
  CookScript();
  MixedOwnership();
  MissingPotObjectData();
  SelectedPotChecks();
  SharedPots();
  ChoiceHeadProductionChecks();
  WalkStage5aCookChecks();
  CookingSkillRewardChecks();
  PutUncappedAndCoCookChecks();
  Console.WriteLine($"Life cooking production adapter: {passed} passed, 0 failed");
 }
 // 솥 공용 (2026-11-28, 설계 8절 L1~L5): two members and one pot — what is taken out, by whom, where it goes, and who avoids what.
 static (Scene s, AIAgent a, AIAgent b) Two()
 {
  var s = new Scene();
  var a = AIAgent.Cur; a.Name = "A";
  s.W.EntityManager.All.Remove(s.Pot1); AICook.Forget(new int2(1, 0), "test");   // one pot (2,0)
  var b = new AIAgent {Name = "B"}; AIAgent.All.Add(b);
  AIAgent.Cur = b; AICook.Observe(s.W, s.Player, s.O.pos, 100); AIAgent.Cur = a;
  return (s, a, b);
 }
 static AICook.PotMem Mem(Entity pot, Scene s) { var t = AIBody.TileOf(s.W.EntityManager.GetComponentData<LocalTransform>(pot).Position); return AICook.KnownPots().Single(m => m.tile.x == t.x && m.tile.y == t.y); }
 static void SharedPots()
 {
  AIVision.Visible = true;
  // L1: A's finished dish; B needs the pot → clears it out (not B's progress, owed to a shared chest), puts; A's take finds its dish gone
  var (s, a, b) = Two();
  s.Mine(s.Pot2); Done(s, s.Pot2, 3);
  AIAgent.Cur = b;
  AILife.GoalSel = Goal("put", 3, item: "Mushroom#v2", second: "Berry"); AILife.GoalMode = "put";
  var row = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
  Check(row.actionMode == "clearout" && !row.progress && row.life.Mode == "clearout" && !row.life.MatchesGoal && row.cook.Clearout && !row.cook.Keep && row.cook.Mode == "take" && row.itemCount == 3,
        "L1: B's put meets A's finished dish → the clearout first, no progress of the put, not kept: " + row.key);
  AIGoals.GoalRevision = 7; row = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
  Check(row.life.GoalRevision == 7, "L1: the clearout carries the goal revision of now (the execution check AILife.ExecuteStale refuses one of another goal)");
  AIGoals.GoalRevision = 1; row = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
  var sk = s.Skill(row); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f);
  Check(sk.IsClearout && sk.Status == SkillStatus.Done && AIShare.Owed.Count == 1 && AIShare.Owed[0].item == "CookedSoup" && AIShare.Owed[0].n == 3 && AIShare.Owed[0].clear && AIShare.Marked.Count == 0,
        "L1: the dish taken out is owed to a shared chest at once, not marked before the step ends (N1)");
  row = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
  Check(row.actionMode == "put" && row.progress && row.life.MatchesGoal, "L1: the pot is empty now → B's put row (the step's own work)");
  sk = s.Skill(row); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f); s.Consume(); sk.Tick(s.W, s.Player, .2f);
  Check(sk.ConfirmedWork == 3 && !sk.IsClearout, "L1: B's put confirms 3 (the clearout counted none)");
  AICook.MarkStepOwedNow();
  Check(AIShare.Marked.Count == 1 && AIShare.Marked[0].Single().item == "CookedSoup" && AIShare.Marked[0].Single().n == 3, "L1: the step end marks the owed once (deposit right after)");
  AIAgent.Cur = a;
  AICook.Observe(s.W, s.Player, s.O.pos, 200);
  Check(Mem(s.Pot2, s).rec == null, "L1: A's record went (its dish is no longer in the pot)");
  AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
  Check(AICook.ScriptRows(s.W, s.Player, s.O, "").Count == 0, "L1: A's take touches nothing of B's cooking pot (no take, no wait)");
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out string note, out string lost, out bool toBag);
  Check(lost.StartsWith("B가 꺼내 공용 상자에 맡김(곧 넣음)") && !toBag && lost.Contains("take where=base item=CookedSoup") && note.Contains("피함: B가 요리 중"), "L1 (②): B cleared it out into a shared chest → A's take says who and where to look: " + lost + " / " + note);
  AILife.GoalSel = Goal("take", 3, item: "Mushroom#v2");
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out _, out string other, out _);
  Check(other == "", "L1: a take of another item does not get those words");
  AILife.GoalSel = Goal("take", 3);
  AIBrain.Goal = new AIGoal {kind = GoalKind.Cook, mode = "take", count = 3}; AIBody.Current = null;
  Check(!AICook.GoalDone(s.W, s.Player, out _) && AICook.StallNote(s.W, s.Player).StartsWith(lost), "L1: the decision model's take is not done by them; its stalled words start with them");
  AICook.LostSaid();
  Check(!AICook.LostNote("", "", out _, out _), "L1: the words are said once");
  AIBrain.Goal = new AIGoal();

  // L2: A's put fails after input0 (a plain record: A may fill; for B it is stalled → B clears it out); while A sends, B avoids
  (s, a, b) = Two();
  AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
  var put = AICook.ScriptRows(s.W, s.Player, s.O, "").Single(); sk = s.Skill(put); sk.Tick(s.W, s.Player, 0);
  AIAgent.Cur = b; AILife.GoalSel = Goal("put", 2, item: "Mushroom#v2", second: "Berry");
  Check(AICook.ScriptRows(s.W, s.Player, s.O, "").Count == 0, "L2: A is sending into the empty pot → B neither puts nor clears (넣는 중)");
  AIAgent.Cur = a; s.Consume();
  var bag = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player); bag[put.cook.SlotB] = Item(ObjectID.Mushroom, 10, 5);
  sk.Tick(s.W, s.Player, .1f);
  Check(sk.Status == SkillStatus.Failed && Mem(s.Pot2, s).rec != null && !Mem(s.Pot2, s).rec.Putting, "L2: the failed put leaves A a plain record of input0: " + sk.Reason);
  AILife.GoalSel = Goal("fill", 2); AILife.GoalMode = "fill";
  Check(AICook.ScriptRows(s.W, s.Player, s.O, "").Any(r => r.actionMode == "fill"), "L2: A may fill its half pot");
  AIAgent.Cur = b; AILife.GoalSel = Goal("put", 2, item: "Mushroom#v2", second: "Berry"); AILife.GoalMode = "put";
  row = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
  Check(row.actionMode == "clearout" && row.cook.Mode == "clear" && row.cook.TargetSlot == 0 && !row.cook.Keep, "L2: for B the half pot is stalled → clear out input0 to a shared chest: " + row.key);
  AIAgent.Cur = a; AICook.Observe(s.W, s.Player, s.O.pos, 150);   // A's last look: its Root alone in the pot
  AIAgent.Cur = b; sk = s.Skill(row); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f);
  Check(sk.Status == SkillStatus.Done && AIShare.Owed.Any(o => o.item == "Root"), "L2: B's clearout takes the Root out, owed to a shared chest");
  AIAgent.Cur = a; AICook.Observe(s.W, s.Player, s.O.pos, 160); AILife.GoalSel = Goal("take", 2); AILife.GoalMode = "take";
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out _, out lost, out toBag);
  Check(lost.StartsWith("B가 꺼내 공용 상자에 맡김(곧 넣음)") && !toBag && lost.Contains("내가 넣은 Root") && lost.Contains("item=Root"), "L2: A's words name who and what went to the chest (its ingredient, no dish was made): " + lost);
  // L2b: cancelled after the first send, nothing went in → no record (B may use the pot)
  (s, a, b) = Two();
  AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
  put = AICook.ScriptRows(s.W, s.Player, s.O, "").Single(); sk = s.Skill(put); sk.Tick(s.W, s.Player, 0);
  Check(Mem(s.Pot2, s).rec != null && Mem(s.Pot2, s).rec.Putting, "L2b: the first send writes a Putting record");
  sk.Cleanup(s.W);
  Check(Mem(s.Pot2, s).rec == null, "L2b: cancelled with nothing in → the Putting record goes (N3)");
  AIAgent.Cur = b; AILife.GoalSel = Goal("put", 2, item: "Mushroom#v2", second: "Berry");
  Check(AICook.ScriptRows(s.W, s.Player, s.O, "").Single().actionMode == "put", "L2b: B may put again");
  AIAgent.Cur = a;
  // L2c: the send request refused → no record
  (s, a, b) = Two();
  AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
  put = AICook.ScriptRows(s.W, s.Player, s.O, "").Single(); sk = s.Skill(put); AICraft.Refuse = true; sk.Tick(s.W, s.Player, 0); AICraft.Refuse = false;
  Check(sk.Status == SkillStatus.Failed && Mem(s.Pot2, s).rec == null, "L2c: the send not queued → no record (N3): " + sk.Reason);

  // L3: an asymmetric leftover (2 · 0) of A → stalled for B, no 'cooking' words; B clears it out when it needs the pot
  (s, a, b) = Two();
  s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[0] = Item(ObjectID.Root, 2, 7); s.Mine(s.Pot2);
  AIAgent.Cur = b; AILife.GoalSel = Goal("put", 2, item: "Mushroom#v2", second: "Berry"); AILife.GoalMode = "put";
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out note, out _, out _);
  Check(note.Contains("멈춤") && !note.Contains("요리 중"), "L3: the leftover is stalled, not cooking: " + note);
  Check(AICook.ScriptRows(s.W, s.Player, s.O, "").Single().actionMode == "clearout", "L3: B needs the pot → the clearout");
  AIAgent.Cur = a;

  // L4: the host's dish (no record) cooking → nobody takes; finished → a take step takes it, a step with no mode only when food is needed
  (s, a, b) = Two();
  Cooking(s, s.Pot2, 2);
  AILife.GoalSel = Goal("take", 2); AILife.GoalMode = "take";
  Check(AICook.ScriptRows(s.W, s.Player, s.O, "").Count == 0, "L4: the host's dish cooking (output 2) → no take, no wait (M2)");
  AILife.GoalSel = null; AILife.GoalMode = "";
  Check(AICook.Candidates(s.W, s.Player, s.O, "").Count == 0, "L4: no mode → nothing from the host's cooking pot");
  Done(s, s.Pot2, 2);
  AILife.GoalSel = Goal("take", 2); AILife.GoalMode = "take";
  Check(AICook.ScriptRows(s.W, s.Player, s.O, "").Single().actionMode == "take", "L4: finished → the take step takes it");
  AILife.GoalSel = null; AILife.GoalMode = "";
  var bagH = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player); for (int i = 0; i < bagH.Count; i++) bagH[i] = default;   // no pair: the pot is not needed
  AIFood.Bag.Add(new AIFood.Food {id = ObjectID.Berry, count = 3, hunger = 5}); s.O.hunger = 90;
  Check(AICook.Candidates(s.W, s.Player, s.O, "").Count == 0, "L4: no mode, fed and food in the bag → the host's finished dish is left");
  s.O.hunger = 40;
  Check(AICook.Candidates(s.W, s.Player, s.O, "").Single().actionMode == "take", "L4: no mode, hungry → takes the finished dish");
  s.O.hunger = -1;

  // L5: A's record on a pot B put into and finished (another dish) → A's record goes; A does not take B's dish as its own
  (s, a, b) = Two();
  s.Mine(s.Pot2);
  AIAgent.Cur = b; s.Mine(s.Pot2, ObjectID.Mushroom, 2, ObjectID.Berry, 0, 102); Done(s, s.Pot2, 2, 102);
  AIAgent.Cur = a; AICook.Observe(s.W, s.Player, s.O.pos, 300);
  Check(Mem(s.Pot2, s).rec == null, "L5: A's record is no longer valid → dropped (N4)");
  AIFood.Bag.Add(new AIFood.Food {id = ObjectID.Berry, count = 3, hunger = 5}); s.O.hunger = 90;
  var bagL = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player); for (int i = 0; i < bagL.Count; i++) bagL[i] = default;
  Check(AICook.Candidates(s.W, s.Player, s.O, "").Count == 0, "L5: fed, A does not take B's dish as its own");
  s.O.hunger = -1; AIFood.Bag.Clear();
  AILife.GoalSel = null; AILife.GoalMode = "";

  // L6: who took my dish out — B's take step put it in B's bag (실기 t=706.6: ChatGPT's 'cook mode=take' took Claude's soup) → A's words
  // say so, no chest take; nobody's record (the host emptied it) → maybe in a chest
  (s, a, b) = Two();
  s.Mine(s.Pot2); Done(s, s.Pot2, 3);
  AIAgent.Cur = b; AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
  row = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
  Check(row.actionMode == "take" && row.cook.FromOther && !row.cook.Clearout, "L6 (①): B's take of A's finished dish is a take of another's dish");
  sk = s.Skill(row); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f);
  Check(sk.ConfirmedReceived == 3 && AIShare.Owed.Count == 0, "L6 (①): B keeps it in its bag (nothing owed)");
  AIAgent.Cur = a; AICook.Observe(s.W, s.Player, s.O.pos, 500); AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out _, out lost, out toBag);
  Check(toBag && lost.StartsWith("B가 꺼내 가방에 가져감") && !lost.Contains("take where=base") && lost.Contains("공용 상자에는 없음"), "L6 (①): A's words: B took it into its bag, no chest take: " + lost);
  AIBrain.Goal = new AIGoal {kind = GoalKind.Cook, mode = "take", count = 3};
  Check(AICook.StallNote(s.W, s.Player).StartsWith(lost), "L6 (①): the decision model's stalled words start with them");
  AIBrain.Goal = new AIGoal();
  (s, a, b) = Two();
  s.Mine(s.Pot2); Done(s, s.Pot2, 3); AICook.Observe(s.W, s.Player, s.O.pos, 600);
  s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[2] = default;   // the host took it (no member's record)
  AICook.Observe(s.W, s.Player, s.O.pos, 601); AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out _, out lost, out toBag);
  Check(!toBag && lost.StartsWith("누가 꺼냄(호스트일 수 있음), 상자에 있을 수 있음") && lost.Contains("take where=base item=CookedSoup"), "L6 (③): nobody's record → maybe the host, maybe in a chest: " + lost);
  // L6 (① late): A sees its dish gone before B's take is confirmed → still ① once B's confirm comes (read again at the words)
  (s, a, b) = Two();
  s.Mine(s.Pot2); Done(s, s.Pot2, 3);
  AIAgent.Cur = b; AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
  row = AICook.ScriptRows(s.W, s.Player, s.O, "").Single(); sk = s.Skill(row); sk.Tick(s.W, s.Player, 0); s.Consume();
  AIAgent.Cur = a; AICook.Observe(s.W, s.Player, s.O.pos, 700);
  AIAgent.Cur = b; sk.Tick(s.W, s.Player, .1f);
  AIAgent.Cur = a; AICook.ScriptFacts(s.W, s.Player, out _, out _, out _, out lost, out toBag);
  Check(sk.ConfirmedReceived == 3 && toBag && lost.StartsWith("B가 꺼내 가방에 가져감"), "L6 (① late): seen gone before B's confirm, B's record read again → ①: " + lost);
  // L6 (① clearout kept): B clears out A's stalled Root for its own put of Root → kept in B's bag → ①
  (s, a, b) = Two();
  s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[0] = Item(ObjectID.Root, 2, 7); s.Mine(s.Pot2); AICook.Observe(s.W, s.Player, s.O.pos, 710);
  AIAgent.Cur = b; AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
  row = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
  Check(row.actionMode == "clearout" && row.cook.Keep && row.cook.FromOther, "L6 (① clearout kept): B's clearout of A's Root keeps it (B puts Root)");
  sk = s.Skill(row); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f);
  AIAgent.Cur = a; AICook.Observe(s.W, s.Player, s.O.pos, 711); AILife.GoalSel = Goal("take", 2); AILife.GoalMode = "take";
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out _, out lost, out toBag);
  Check(AIShare.Owed.Count == 0 && toBag && lost.StartsWith("B가 꺼내 가방에 가져감") && lost.Contains("내가 넣은 Root"), "L6 (① clearout kept): A's words: B took the Root into its bag: " + lost);
  // L6: a take of my own dish leaves no record for anyone
  (s, a, b) = Two();
  s.Mine(s.Pot2); Done(s, s.Pot2, 3); AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
  Check(!AICook.ScriptRows(s.W, s.Player, s.O, "").Single().cook.FromOther, "L6: a take of my own dish is not a take of another's (nothing noted)");
  // L6: a record from before my put, or older than LostKeepSeconds, does not match → ③
  long t = 1000000; AICook.Clock = () => t;
  (s, a, b) = Two(); AICook.Clock = () => t;
  Done(s, s.Pot2, 3);   // the host's dish: B takes it first
  AIAgent.Cur = b; AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
  sk = s.Skill(AICook.ScriptRows(s.W, s.Player, s.O, "").Single()); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f);
  t += 100; AIAgent.Cur = a; s.Mine(s.Pot2); Done(s, s.Pot2, 3); AICook.Observe(s.W, s.Player, s.O.pos, 720);
  s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[2] = default; AICook.Observe(s.W, s.Player, s.O.pos, 721);
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out _, out lost, out toBag);
  Check(!toBag && lost.StartsWith("누가 꺼냄(호스트일 수 있음)"), "L6: B's take from before my put is not who took mine → ③: " + lost);
  (s, a, b) = Two(); AICook.Clock = () => t;
  s.Mine(s.Pot2); Done(s, s.Pot2, 3);
  AIAgent.Cur = b; AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
  sk = s.Skill(AICook.ScriptRows(s.W, s.Player, s.O, "").Single()); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f);
  t += (AICook.LostKeepSeconds + 1) * 1000; AIAgent.Cur = a; AICook.Observe(s.W, s.Player, s.O.pos, 730);
  AICook.ScriptFacts(s.W, s.Player, out _, out _, out _, out lost, out toBag);
  Check(!toBag && lost.StartsWith("누가 꺼냄(호스트일 수 있음)"), "L6: B's record older than LostKeepSeconds does not match → ③: " + lost);
  AICook.Clock = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
  AILife.GoalSel = null; AILife.GoalMode = "";

  // PU9b: a pot only the board knows is remembered (heard) and not sent back; seen gone → marked gone on the board, not heard again
  (s, a, b) = Two();
  AIShare.Board.Stations["station:CookingPot@5,0"] = new BoardStation {Key = "station:CookingPot@5,0", Kind = "CookingPot", X = 5, Y = 0, Pot = true, SeenBy = "B", SeenMs = 1000};
  AICook.Observe(s.W, s.Player, s.O.pos, 400);
  var heard = AICook.KnownPots().SingleOrDefault(m => m.tile.x == 5);
  Check(heard != null && heard.heard && !AICook.BoardPots("A").Any(p => p.X == 5) && AICook.BoardPots("A").Any(p => p.X == 2), "PU9b: the board's pot is remembered as heard and not uploaded again (the pot seen is)");
  var d = new AIMemory.Data(); AICook.Export(d);
  Check(d.potHeard != null && d.potHeard.Length == d.potId.Length && d.potHeard.Contains(1), "PU9b: heard is saved beside the pot");
  AICook.Observe(s.W, s.Player, s.O.pos, 401);
  Check(AIShare.Gone.Contains("station:CookingPot@5,0") && !AICook.KnownPots().Any(m => m.tile.x == 5), "PU9b: its tile in view with no pot twice → forgotten and marked gone on the board");
  AICook.Observe(s.W, s.Player, s.O.pos, 402);
  Check(!AICook.KnownPots().Any(m => m.tile.x == 5), "PU9b: not heard back after the gone mark");
 }
 static void SelectedPotChecks()
 {
  var scene = new Scene();
  var selected = scene.Candidate(scene.Select());
  var skill = scene.Skill(selected);
  AIVision.Visible = false;
  var wait = new AICandidate {kind = "cookwait", entity = selected.entity};
  Check(AICook.Stale(scene.W, scene.Player, wait) == "선택한 솥이 현재 관측 밖"
        && AICook.Stale(scene.W, scene.Player, selected) == "선택한 솥이 현재 관측 밖", "waiting and cooking recheck the selected pot's visibility");
  skill.Tick(scene.W, scene.Player, 0);
  Check(skill.Status == SkillStatus.Failed && skill.Reason == "선택한 솥이 현재 보이지 않음"
        && AICraft.Requests.Count == 0, "first transfer stays unsent when the selected pot goes out of view");

  // ChatGPT's path and the removed pot from the 5e90fe46 live session at t=486.2–486.8.
  scene = new Scene();
  var em = scene.W.EntityManager;
  em.Set(scene.Player, new LocalTransform {Position = new float3(-85, 0, 26)});
  var target = scene.Pot(-80, 35);
  var order = scene.Select(n:1, item:"Mushroom#v2", second:"Mushroom#v2");
  order.Where = "pot:CookingPot@-80,35";
  skill = scene.Skill(scene.Candidate(order));
  AIWalkStep.Result = WalkStatus.Moving;
  AIVision.Visible = false;
  skill.Tick(scene.W, scene.Player, .1f);
  Check(skill.Status == SkillStatus.Running && AICraft.Requests.Count == 0, "approach continues to a known target outside the current view");
  em.Set(scene.Player, new LocalTransform {Position = new float3(-83.12f, 0, 28.17f)});
  em.All.Remove(target);
  skill.Tick(scene.W, scene.Player, .6f);
  Check(skill.Status == SkillStatus.Failed && skill.Reason == "선택한 솥이 사라지거나 다른 멤버가 쓰기 시작함"
        && AICraft.Requests.Count == 0, "pot removed mid-approach: the loss stops movement before either ingredient is sent");
  AIWalkStep.Result = WalkStatus.Arrived;
  AIVision.Visible = true;
 }
 static void MissingPotObjectData()
 {
  var scene = new Scene();
  var em = scene.W.EntityManager;
  var pot = em.New();
  em.Set(pot, new CraftingCD {craftingType = CraftingType.Cooking});
  em.Set(pot, new LocalTransform {Position = new float3(5, 0, 0)});
  Check(!AICook.IsKnownPot(scene.W, pot), "unremembered tile: no ObjectDataCD read");
  em.Set(pot, em.GetComponentData<LocalTransform>(scene.Pot1));
  bool missingComponentRead = false;
  try { AICook.IsKnownPot(scene.W, pot); }
  catch (System.Collections.Generic.KeyNotFoundException) { missingComponentRead = true; }
  Check(missingComponentRead, "remembered tile: missing ObjectDataCD surfaces the adapter read error");
 }
 // 솥 공용 (2026-11-28): two members, one world. The other member's dish cooking in the nearer pot is left alone (its put record);
 // the take takes my dish first, then the other finished pot (anyone may take a finished dish).
 static void MixedOwnership()
 {
  var scene = new Scene();
  var em = scene.W.EntityManager;
  var me = AIAgent.Cur;
  var other = new AIAgent {Name = "other"};
  AIAgent.All.Add(other);
  AIAgent.Cur = other;
  AICook.Observe(scene.W, scene.Player, scene.O.pos, 100);
  Check(AICook.IsKnownPot(scene.W, scene.Pot1) && AICook.IsKnownPot(scene.W, scene.Pot2), "the other member remembers both pots it sees (whoever placed them)");
  Cooking(scene, scene.Pot1);
  scene.Mine(scene.Pot1);
  AIAgent.Cur = me;
  AICook.Command(scene.W, scene.Player, Array.Empty<string>());
  string display = AIPlayerSpikeMod.LastReply;
  Check(display.Contains("솥 CookingPot (1,0)") && display.Contains("[other 요리 중]") && display.Contains("솥 CookingPot (2,0)") && display.Contains("[Use]") && !display.Contains("내 솥") && !display.Contains("남의 솥"), "shared pots display: " + display);

  AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2");
  AILife.GoalMode = "put";
  var putRows = AICook.ScriptRows(scene.W, scene.Player, scene.O, "");
  Check(putRows.Count == 2 && putRows[0].entity == scene.Pot2 && putRows[1].entity == scene.Pot1 && putRows.All(r => r.actionMode == "put" && r.itemCount == 2),
        "put: empty pot comes first, matching co-cook pot second: " + string.Join(" | ", putRows.Select(r => r.key)));
  var put = putRows[0];
  var putSkill = scene.Skill(put);
  putSkill.Tick(scene.W, scene.Player, 0);
  var first = scene.Consume();
  putSkill.Tick(scene.W, scene.Player, 0.1f);
  var second = scene.Consume();
  putSkill.Tick(scene.W, scene.Player, 0.2f);
  Check(first.To == scene.Pot2 && second.To == scene.Pot2 && putSkill.ConfirmedWork == 2, "put receipt: " + putSkill.Reason);
  Done(scene, scene.Pot1, 5);
  Done(scene, scene.Pot2, 3, 301);   // my put of Root+Mushroom makes variation 301
  AILife.GoalSel = Goal("take", 2);
  AILife.GoalMode = "take";
  var takes = AICook.ScriptRows(scene.W, scene.Player, scene.O, "");
  Check(takes.Count == 2 && takes[0].entity == scene.Pot2 && takes[1].entity == scene.Pot1 && takes.All(t => t.actionMode == "take"), "take: my dish first, then the other's finished dish: " + string.Join(" | ", takes.Select(t => t.key)));
  var take = takes[0];
  var takeSkill = scene.Skill(take);
  takeSkill.Tick(scene.W, scene.Player, 0);
  var moved = scene.Consume();
  takeSkill.Tick(scene.W, scene.Player, 0.1f);
  Check(moved.From == scene.Pot2 && takeSkill.ConfirmedReceived == 2, "take receipt: " + takeSkill.Reason);
  var remaining = AICook.ScriptRows(scene.W, scene.Player, scene.O, "")[0];
  var skill = scene.Skill(remaining);
  em.Set(scene.Pot2, new ObjectDataCD {objectID = ObjectID.Root});
  Check(!AICook.IsKnownPot(scene.W, scene.Pot2), "same tile with a different object ID is not the remembered pot");
  em.All.Remove(scene.Pot2);
  skill.Tick(scene.W, scene.Player, 0);
  Check(skill.Status == SkillStatus.Failed && skill.Reason == "선택한 솥이 사라지거나 다른 멤버가 쓰기 시작함" && AICraft.Requests.Count == 0,
        "selected pot removed before use: " + skill.Reason);
 }
 // 요리 스크립트 (2026-11-14, 2026-11-14-요리기다림판단.md 방안 2): the rows the ① rules load for a cook step (production AICook.ScriptRows /
 // ScriptFacts) and the life entries of a waiting or finished pot.
 static LifeSelection Goal(string mode,int n=0,string where="",string item="",string second="")=>new LifeSelection{Branch="cook",Mode=mode,Item=item,Second=second,Where=where,RequestedCount=n,MatchesGoal=true};
 static void Cooking(Scene s,Entity pot,int outN=0){var b=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(pot);b[0]=Item(ObjectID.Root,2,7);b[1]=Item(ObjectID.Mushroom,2,2);if(outN>0)b[2]=Item(ObjectID.CookedSoup,outN,702);}
 static void Done(Scene s,Entity pot,int outN,int variation=702){var b=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(pot);b[0]=default;b[1]=default;b[2]=Item(ObjectID.CookedSoup,outN,variation);}
 static void CookScript()
 {
  AIVision.Visible=true;
  // where 없는 take: the cooking pot gets a wait beside it (bound to that pot), the empty pot nothing
  var s=new Scene();Cooking(s,s.Pot2);s.Mine(s.Pot2);AILife.GoalSel=Goal("take",3);AILife.GoalMode="take";
  var rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].kind=="cookwait"&&rows[0].entity==s.Pot2&&rows[0].life.Where=="pot:CookingPot@2,0"&&rows[0].life.Mode=="wait"&&rows[0].life.MatchesGoal,"script: take with no where + my dish cooking → its wait row, bound to the pot (the empty pot gives none)");
  Check(AICook.Candidates(s.W,s.Player,s.O,"").Count==0,"a take without a named pot adds no direct row while the script waits for the bound pot");
  // where 없는 take: an output → the take row of the requested count, bound to the pot and the goal
  s=new Scene();Done(s,s.Pot2,5);
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].kind=="cook"&&rows[0].actionMode=="take"&&rows[0].entity==s.Pot2&&rows[0].itemCount==3&&rows[0].life.Where=="pot:CookingPot@2,0"&&rows[0].life.OfferedCount==3&&rows[0].life.MatchesGoal,"script: take with no where + a finished pot → the take of the requested 3 of 5, bound to the pot");
  // output and still cooking: the take (the rules take before they wait)
  s=new Scene();Cooking(s,s.Pot2,2);s.Mine(s.Pot2);
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].kind=="cook"&&rows[0].actionMode=="take"&&rows[0].itemCount==2,"script: a pot with output that still cooks → the take row (2 now)");
  // 솥 여럿: one row per pot, nearest first; each pot by its state
  s=new Scene();Cooking(s,s.Pot1);s.Mine(s.Pot1);Done(s,s.Pot2,4);
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==2&&rows[0].kind=="cookwait"&&rows[0].entity==s.Pot1&&rows[1].kind=="cook"&&rows[1].entity==s.Pot2,"script: two pots (nearer cooking, farther finished) → a wait row for the nearer, a take row for the farther (the rules pick the take)");
  s=new Scene();Done(s,s.Pot1,1);Done(s,s.Pot2,4);
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==2&&rows[0].entity==s.Pot1&&rows[1].entity==s.Pot2&&rows.All(r=>r.actionMode=="take"),"script: two finished pots → take rows nearest first");
  // a where: only that pot (a take of a cooking pot gets its wait, which the ordinary build never gave)
  s=new Scene();Cooking(s,s.Pot1);Cooking(s,s.Pot2);s.Mine(s.Pot2);AILife.GoalSel=Goal("take",3,"pot:CookingPot@2,0");
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].kind=="cookwait"&&rows[0].entity==s.Pot2,"script: take with a where, that pot cooking → its wait only (not the other pot's)");
  // wait goal: the wait while it cooks; a finished pot gives no row (its output is the next take step's, not the wait's)
  s=new Scene();Cooking(s,s.Pot2);s.Mine(s.Pot2);AILife.GoalSel=Goal("wait");AILife.GoalMode="wait";
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].kind=="cookwait"&&rows[0].entity==s.Pot2,"script: wait with no where + a cooking pot → its wait row");
  s=new Scene();Done(s,s.Pot2,3);
  Check(AICook.ScriptRows(s.W,s.Player,s.O,"").Count==0,"script: wait + only a finished pot → no row (blocked by the rules, the take is left to the take step)");
  // put with the ingredients left open: each empty pot nearest first, a pair better than raw; a named first ingredient keeps it
  s=new Scene();AILife.GoalSel=Goal("put",3);AILife.GoalMode="put";
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==2&&rows[0].entity==s.Pot1&&rows[0].actionMode=="put"&&rows[0].itemCount==3&&rows[0].cook.A!=ObjectID.Root&&rows[0].cook.B!=ObjectID.Root,"script: put with no where and no ingredients → each empty pot (nearest first) with a pair better than raw (no Root pair: raw Root is better)");
  AILife.GoalSel=Goal("put",3,item:"Root#v7");
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==2&&rows[0].cook.A==ObjectID.Root&&rows[0].cook.B!=ObjectID.Root,"script: put item=Root, second open → Root with the partner that loses the least over raw (not Root+Root)");
  s=new Scene();Cooking(s,s.Pot1);AILife.GoalSel=Goal("put",3,item:"Mushroom#v2",second:"Berry");
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].entity==s.Pot2&&rows[0].cook.A==ObjectID.Mushroom&&rows[0].cook.B==ObjectID.Berry,"script: put with both ingredients named → the empty pot only (the pot nobody known is cooking in takes no put nor clearout)");
  // remembered pots out of view: the walk; output remembered first; a pot remembered empty is no take's walk
  s=new Scene();AIVision.Visible=false;AILife.GoalSel=Goal("take",3);AILife.GoalMode="take";
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==2&&rows.All(r=>r.kind=="dig"&&r.walkTarget==WalkTargetKind.CookPot)&&rows[0].life.Where=="pot:CookingPot@1,0","script: known pots out of view, state unknown → their walks, nearest first");
  var mems=AICook.KnownPots();var m2=mems.Single(m=>m.tile.x==2);var m1=mems.Single(m=>m.tile.x==1);m2.lastLook=new PotLook();m2.outN=2;m1.lastLook=new PotLook();m1.outN=0;m1.busy=false;
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].life.Where=="pot:CookingPot@2,0","script: remembered output first; a pot remembered empty is not walked to for a take");
  // 검수 L3: put walks only to pots remembered empty (or never seen); a pot remembered with something in takes no put
  m2.busy=true;AILife.GoalSel=Goal("put",3);AILife.GoalMode="put";
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].life.Where=="pot:CookingPot@1,0","script: put → the pot remembered empty, not the one remembered with something in (검수 L3)");
  // 검수 L3: 'cooking' is both inputs (a pot with one input left is not waited for nor walked to for a take)
  m2.outN=0;m2.busy=true;m2.cooking=false;m1.busy=true;m1.cooking=true;AILife.GoalSel=Goal("take",3);AILife.GoalMode="take";
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].life.Where=="pot:CookingPot@1,0","script: take → the pot remembered cooking, not the one with one input left (검수 L3)");
  AILife.GoalSel=Goal("fill",2);AILife.GoalMode="fill";m1.busy=false;m1.cooking=false;
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].life.Where=="pot:CookingPot@2,0","script: fill → the pot remembered with one input, not the empty one");
  // 검수 M2: no mode — an empty remembered pot is walked to when the bag has a better pair, not without one
  m1.lastLook=new PotLook();m1.outN=0;m1.busy=false;m2.busy=false;AILife.GoalSel=Goal("");AILife.GoalMode="";
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==2&&rows.All(r=>r.kind=="dig"),"script: no mode, pots remembered empty out of view, a better pair in the bag → their walks (검수 M2)");
  var bagM=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);for(int i=0;i<bagM.Count;i++)bagM[i]=default;bagM[0]=Item(ObjectID.Root,4,7);
  Check(AICook.ScriptRows(s.W,s.Player,s.O,"").Count==0,"script: no mode, pots remembered empty, only Root (raw is better) → no walk");
  AIVision.Visible=true;
  // the last look records 'cooking' (both inputs) apart from 'busy' (anything in)
  s=new Scene();Cooking(s,s.Pot1);s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[0]=Item(ObjectID.Root,3,7);AICook.Observe(s.W,s.Player,s.O.pos,100);
  mems=AICook.KnownPots();
  Check(mems.Single(m=>m.tile.x==1).cooking&&mems.Single(m=>m.tile.x==1).busy&&!mems.Single(m=>m.tile.x==2).cooking&&mems.Single(m=>m.tile.x==2).busy,"memory: a pot with both inputs is remembered cooking, one with one input only busy");
  // fill with the item left open: the pot with one input, the partner that loses the least; clear with no slot: the slot that holds something
  s=new Scene();s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[0]=Item(ObjectID.Root,3,7);s.Mine(s.Pot2);AILife.GoalSel=Goal("fill",2);AILife.GoalMode="fill";
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].entity==s.Pot2&&rows[0].actionMode=="fill"&&rows[0].cook.TargetSlot==1&&rows[0].cook.A!=ObjectID.Root&&rows[0].itemCount==2,"script: fill with no item → the one-input pot's empty input1, a partner other than Root (the empty pot takes no fill)");
  s=new Scene();s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[1]=Item(ObjectID.Root,3,7);s.Mine(s.Pot2,ObjectID.Mushroom,2,ObjectID.Root,7);AILife.GoalSel=Goal("clear");AILife.GoalMode="clear";
  rows=AICook.ScriptRows(s.W,s.Player,s.O,"");
  Check(rows.Count==1&&rows[0].entity==s.Pot2&&rows[0].actionMode=="clear"&&rows[0].cook.TargetSlot==1&&rows[0].itemCount==3,"script: clear with no slot → input1, the slot that holds the leftover (input0 is empty)");
  // the facts the rules read: output count, time left, the blocked words
  s=new Scene();Cooking(s,s.Pot1,1);s.Mine(s.Pot1);Done(s,s.Pot2,4);AILife.GoalSel=Goal("take",3);AILife.GoalMode="take";
  AICook.ScriptFacts(s.W,s.Player,out int outN,out float left,out string note,out string lost,out _);
  Check(outN==5&&left<0f&&note.Contains("솥 CookingPot (1,0)")&&!note.Contains("내 솥")&&note.Contains("가방 재료")&&lost=="","script facts: the output of the step's pots in view it may take from, the pots and the bag in the words: "+note);
  AILife.GoalSel=Goal("take",3,"pot:CookingPot@1,0");AICook.ScriptFacts(s.W,s.Player,out outN,out left,out note,out lost,out _);
  Check(outN==1&&!note.Contains("(2,0)"),"script facts: a where counts that pot only");
  // The wait selection of a finished pot gives the take when the goal is that take
  s=new Scene();Done(s,s.Pot2,3);AILife.GoalSel=Goal("take",2);AILife.GoalMode="take";
  var waitSel=new LifeSelection{Branch="cook",Mode="wait",Where="pot:CookingPot@2,0",MatchesGoal=false};
  var waitRow=AICook.ExactCandidate(s.W,s.Player,s.O,"",waitSel);
  Check(waitRow!=null&&waitRow.kind=="cook"&&waitRow.actionMode=="take"&&waitRow.itemCount==2&&waitRow.life.Mode=="take"&&waitRow.life.MatchesGoal,"wait row: cook take goal, the wait selection of a finished pot → the take row (bound to the take goal, its count), not a dead end");
  AILife.GoalSel=Goal("wait");AILife.GoalMode="wait";
  waitRow=AICook.ExactCandidate(s.W,s.Player,s.O,"",waitSel);
  Check(waitRow==null,"wait row: under a wait goal the finished pot gives no row (the output is left to the take step)");
  Cooking(s,s.Pot2);s.Mine(s.Pot2);waitRow=AICook.ExactCandidate(s.W,s.Player,s.O,"",waitSel);
  Check(waitRow!=null&&waitRow.kind=="cookwait"&&waitRow.entity==s.Pot2,"wait row: a cooking pot gives the wait beside it");
  AILife.GoalSel=null;AILife.GoalMode="";
 }
 static void ChoiceHeadProductionChecks()
 {
  string Head(AICandidate c)
  {
   string mode=!string.IsNullOrEmpty(c.actionMode)?c.actionMode:c.life!=null?c.life.Mode:"";
   string item=c.itemId!=ObjectID.None?c.itemId.ToString():"";
   return AIChoiceHead.Short(c.kind,c.key,mode,item,c.targetLabel,c.hasTile,c.tile.x,c.tile.y);
  }
  var s=new Scene();
  var put=s.Candidate(s.Select("put"));
  Check(put!=null&&Head(put)=="요리 넣기 Root (2,0)","production AICook put literal head: "+Head(put));
  s=new Scene();s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[0]=Item(ObjectID.Root,3,7);s.Mine(s.Pot2);
  var fill=s.Candidate(s.Select("fill",2,"Mushroom#v2",""));
  Check(fill!=null&&Head(fill)=="요리 넣기 Mushroom (2,0)","production AICook fill literal head: "+Head(fill));
  s=new Scene();s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[2]=Item(ObjectID.CookedSoup,3,702);s.Mine(s.Pot2);
  var take=s.Candidate(s.Select("take",2,"CookedSoup#v702",""));
  Check(take!=null&&Head(take)=="요리 꺼내기 CookedSoup (2,0)","production AICook take literal head: "+Head(take));
  s=new Scene();s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[0]=Item(ObjectID.Root,3,7);s.Mine(s.Pot2);
  var clear=s.Candidate(s.Select("clear",0,"slot0",""));
  Check(clear!=null&&Head(clear)=="요리 비우기 Root (2,0)","production AICook clear literal head: "+(clear==null?"null":Head(clear)));
  s=new Scene();s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[0]=Item(ObjectID.Root,2,7);s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2)[1]=Item(ObjectID.Mushroom,2,2);s.Mine(s.Pot2);
  var wait=s.Candidate(s.Select("wait",1,"",""));
  Check(wait!=null&&Head(wait)=="요리 대기 (2,0)","production AICook cookwait literal head: "+(wait==null?"null":Head(wait)));
 }
 static void WalkStage5aCookChecks()
 {
  try
  {
   // 1) Offscreen empty pot WITH known route but 0 valid ingredient pairs -> ExactCandidate, ScriptRows, and EvaluateCookApproach emit 0 CookWalk + ingredient-shortage reason.
   var s=new Scene();
   var bag=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);
   for(int i=0;i<bag.Count;i++)bag[i]=default;
   AIVision.Visible=false;
   AIVision.VisibleAt=null;
   AIApproach.BlockedStands.Clear();
   var exactZero=s.Candidate(s.Select("put",2));
   AILife.GoalSel=Goal("put",2);AILife.GoalMode="put";
   var rowsZero=AICook.ScriptRows(s.W,s.Player,s.O,"");
   var gPut=new AIGoal{kind=GoalKind.Cook,mode="put",count=2};
   var probeZero=AICook.EvaluateCookApproach(s.W,s.Player,s.O,gPut,"",false,null,null);
   AIBrain.Goal=gPut;
   string stallZero=AICook.StallNote(s.W,s.Player);
   Check(exactZero==null&&rowsZero.Count==0&&!probeZero.Eligible&&stallZero.Contains("재료"),
    $"W5a-cook-1: offscreen empty pot with known route and 0 ingredient pairs emits 0 CookWalk (exact={exactZero==null} rows={rowsZero.Count} probe={probeZero.Eligible} stall='{stallZero}')");

   // 2) ScriptFacts includes offscreen blocked pot's coords & route failure reason even when another pot is visible.
   s=new Scene();
   Cooking(s,s.Pot1,1); // Pot1 (1,0) visible & busy
   AICook.Observe(s.W,s.Player,s.O.pos,100);
   AIVision.Visible=true;
   AIVision.VisibleAt=t=>t.x==1; // Pot1 visible, Pot2 (2,0) offscreen
   AIApproach.BlockedStands.Clear();
   AIApproach.BlockedStands.Add(new int2(2,0)); // Pot2 stand blocked
   AILife.GoalSel=Goal("put",2);AILife.GoalMode="put";
   AICook.ScriptFacts(s.W,s.Player,out _,out _,out string noteBoth,out _,out _);
   Check(noteBoth.Contains("(1,0)")&&noteBoth.Contains("(2,0)")&&noteBoth.Contains("길 막힘"),
    "W5a-cook-2: ScriptFacts preserves offscreen blocked pot coords & route failure reason beside visible pot: "+noteBoth);

   // 3) Delta-1 C6: Pot & route are valid, bag holds OTHER cook ingredients (Mushroom + Berry), but the REQUESTED pair (Root#v7 + Mushroom#v2) is missing ->
   //    0 walk, ScriptMaterialShortWhy specifies requested pair, and real CraftScriptState.Decide why_ended specifies that exact shortage (NOT generic fallback)!
   s=new Scene();
   bag=s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);
   for(int i=0;i<bag.Count;i++)bag[i]=default;
   bag[0]=Item(ObjectID.Mushroom,10,2);
   bag[1]=Item(ObjectID.Berry,10,0); // other cook ingredients exist in bag!
   AIVision.Visible=false;
   AIVision.VisibleAt=null;
   AIApproach.BlockedStands.Clear(); // route to both pots is valid!
   AILife.GoalSel=new LifeSelection{Branch="cook",Mode="put",Item="Root#v7",Second="Mushroom#v2",RequestedCount=2,MatchesGoal=true};
   AILife.GoalMode="put";
   AIBrain.Goal=new AIGoal{kind=GoalKind.Cook,mode="put",count=2};
   var rowsReqShort=AICook.ScriptRows(s.W,s.Player,s.O,"");
   var probeReqShort=AICook.EvaluateCookApproach(s.W,s.Player,s.O,AIBrain.Goal,"",false,null,null);
   string shortWhy=AICook.ScriptMaterialShortWhy(s.W,s.Player);
   AICook.ScriptFacts(s.W,s.Player,out _,out _,out string noteReqShort,out _,out _);
   var cs=new CraftScriptState(1);
   var decShort=cs.Decide(Array.Empty<CraftRow>(),new CraftFacts
   {
    Now=20f,Step=GoalKind.Cook,Mode="put",StepKey="c6-cook",Hp=100,MaxHp=100,
    CookNote=noteReqShort,CookShortWhy=shortWhy,CookNoWay=AICook.ScriptNoWay,
   },CraftScriptParams.Default);
   Check(rowsReqShort.Count==0&&!probeReqShort.Eligible
    &&shortWhy.Contains("Root#v7")&&shortWhy.Contains("Mushroom#v2")
    &&decShort.Blocked&&decShort.BlockedKind==StepWhy.MaterialShort&&!decShort.MoveBlocked
    &&decShort.BlockedWhy.Contains("Root#v7")&&decShort.BlockedWhy.Contains("Mushroom#v2")
    &&!decShort.BlockedWhy.Contains("빈 솥 또는 같은 재료 요리 중 솥·맞는 재료 짝·출력 종류"),
    $"W5a-C6 cook: requested pair missing with other ingredients in bag emits 0 walk and specific why_ended (rows={rowsReqShort.Count} why='{decShort.BlockedWhy}')");

   // 4) Delta-1 C12 (cook): ScriptFacts scopes route failure to exhausted targetKey & eligible base/mode pots only —
   //    NEVER attaches path failure from an out-of-base pot or a mode-incompatible busy pot!
   s=new Scene();
   var potOutBase=s.Pot(50); // outside base (x=50)
   Cooking(s,s.Pot1,1); // Pot1 (1,0) is busy/cooking -> mode="put" ineligible (MemoryRank=-1)
   AICook.Observe(s.W,s.Player,s.O.pos,100);
   AIVision.Visible=false;
   AIVision.VisibleAt=null;
   AIShare.InSharedBaseHook=(x,y)=>x<20; // (1,0) & (2,0) in base; (50,0) outside base
   AIApproach.BlockedStands.Clear();
   AIApproach.BlockedStands.Add(new int2(1,0));  // busy Pot1 blocked
   AIApproach.BlockedStands.Add(new int2(50,0)); // out-of-base Pot3 blocked
   // Case A: exhausted targetKey is Pot2 (2,0) which is blocked -> only (2,0) failure appears, NOT (1,0) or (50,0)!
   AIApproach.BlockedStands.Add(new int2(2,0));
   AILife.GoalSel=Goal("put",2);AILife.GoalMode="put";
   AIBrain.Goal=new AIGoal{kind=GoalKind.Cook,mode="put",count=2};
   AICook.ScriptFacts(s.W,s.Player,out _,out _,out string noteTarget2,out _,out _,targetKey:"pot:CookingPot@2,0");
   // Case B: Pot2 (2,0) has a valid route while only out-of-base (50,0) and mode-incompatible (1,0) are blocked -> NO path failure attached!
   AIApproach.BlockedStands.Remove(new int2(2,0));
   AICook.ScriptFacts(s.W,s.Player,out _,out _,out string noteNoOutOfScope,out _,out _,targetKey:"pot:CookingPot@2,0");
   Check(noteTarget2.Contains("솥 (2,0)로 갈 길 없음")&&!noteTarget2.Contains("솥 (50,0)로 갈 길 없음")&&!noteTarget2.Contains("솥 (1,0)로 갈 길 없음")
    &&!noteNoOutOfScope.Contains("로 갈 길 없음"),
    $"W5a-C12 cook: ScriptFacts attaches only exhausted in-scope pot path failure (target2='{noteTarget2}' clean='{noteNoOutOfScope}')");
  }
  finally
  {
   AIVision.Visible=true;
   AIVision.VisibleAt=null;
   AIApproach.BlockedStands.Clear();
   AIShare.InSharedBaseHook=null;
   AILife.GoalSel=null;AILife.GoalMode="";
   AIBrain.Goal=new AIGoal();
  }
 }

 static System.Collections.Generic.List<AddSkillValueCD> SkillAwards(Scene s)
 {
  var em = s.W.EntityManager;
  var list = new System.Collections.Generic.List<AddSkillValueCD>();
  foreach (var e in em.All)
   if (em.HasComponent<AddSkillValueCD>(e)) list.Add(em.GetComponentData<AddSkillValueCD>(e));
  return list;
 }

 static void SetupCookingSkillScene(Scene s, int extraEffectValue, int rareCondValue, bool withVariants = true, bool useRandomCd = false)
 {
  var em = s.W.EntityManager;
  if (withVariants)
  {
   var rarePrefab = em.New(); PugDatabase.Prefabs[ObjectID.CookedSoupRare] = rarePrefab; em.Set(rarePrefab, new CookedFoodCD());
   var epicPrefab = em.New(); PugDatabase.Prefabs[ObjectID.CookedSoupEpic] = epicPrefab; em.Set(epicPrefab, new CookedFoodCD());
   em.Set(PugDatabase.Prefabs[ObjectID.CookedSoup], new CookedFoodCD { rareVersion = ObjectID.CookedSoupRare, epicVersion = ObjectID.CookedSoupEpic });
  }
  else
  {
   em.Set(PugDatabase.Prefabs[ObjectID.CookedSoup], new CookedFoodCD());
  }
  var rareFlower = em.New(); PugDatabase.Prefabs[ObjectID.RareFlower] = rareFlower; em.Set(rareFlower, new FlowerCD());
  PugDatabase.Infos[ObjectID.RareFlower] = new ObjectInfo { rarity = Rarity.Rare };
  var legIng = em.New(); PugDatabase.Prefabs[ObjectID.LegendaryIng] = legIng;
  PugDatabase.Infos[ObjectID.LegendaryIng] = new ObjectInfo { rarity = Rarity.Legendary };

  var effBuf = em.Buffer<SummarizedConditionEffectsBuffer>(s.Player);
  for (int i = 0; i <= (int)ConditionEffect.ChanceToGainExtraCookedFood; i++) effBuf.Add(default);
  effBuf[(int)ConditionEffect.ChanceToGainExtraCookedFood] = new SummarizedConditionEffectsBuffer { value = extraEffectValue };

  var condBuf = em.Buffer<SummarizedConditionsBuffer>(s.Player);
  for (int i = 0; i <= (int)ConditionID.ChanceForExtraCookedFoodToBeRare; i++) condBuf.Add(default);
  condBuf[(int)ConditionID.ChanceForExtraCookedFoodToBeRare] = new SummarizedConditionsBuffer { value = rareCondValue };

  if (useRandomCd)
   em.Set(s.Player, new RandomCD { Value = Unity.Mathematics.Random.CreateFromIndex(42u) });
 }

 static void CookingSkillRewardChecks()
 {
  // 1) Normal take grants SkillID.Cooking exactly once for confirmed received amount; put/fill/clear/cursor/pending grant 0.
  var s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 0, rareCondValue: 0);
  var pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 5, CookedFoodCD.GetFoodVariation(ObjectID.Mushroom, ObjectID.Berry));
  var c = s.Candidate(s.Select("take", 3, $"CookedSoup#v{pot[2].variation}", ""));
  var skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f);
  Check(SkillAwards(s).Count == 0, "cook-skill: pending take before receipt grants 0 XP");
  s.Consume();
  skill.Tick(s.W, s.Player, 0.1f);
  var awards = SkillAwards(s);
  Check(skill.Status == SkillStatus.Done && awards.Count == 1
   && awards[0].entity == s.Player && awards[0].skillID == SkillID.Cooking && Math.Abs(awards[0].amount - 3f) < 1e-6f
   && AICraft.CreatedItems.Count == 0,
   "cook-skill: normal take grants SkillID.Cooking once for confirmed amount with 0 bonus at 0% chance");

  // 2) Put, clear (raw ingredient), and cursor-only take NEVER grant Cooking XP or bonus food.
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 100);
  UnityEngine.Random.value = 0.0f;
  c = s.Candidate(s.Select("put", 2, "Root#v7", "Mushroom#v2"));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f); s.Consume(); skill.Tick(s.W, s.Player, 0.2f);
  Check(skill.Status == SkillStatus.Done && SkillAwards(s).Count == 0 && AICraft.CreatedItems.Count == 0,
   "cook-skill: put never grants Cooking XP or bonus food");

  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 100);
  UnityEngine.Random.value = 0.0f;
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[1] = Item(ObjectID.Root, 3, 7); s.Mine(s.Pot2, ObjectID.Mushroom, 2, ObjectID.Root, 7);
  c = s.Candidate(s.Select("clear", 0, "slot1", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  Check(skill.Status == SkillStatus.Done && SkillAwards(s).Count == 0 && AICraft.CreatedItems.Count == 0,
   "cook-skill: clear input slot never grants Cooking XP or bonus food");

  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 100);
  UnityEngine.Random.value = 0.0f;
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 3, CookedFoodCD.GetFoodVariation(ObjectID.Mushroom, ObjectID.Berry));
  c = s.Candidate(s.Select("take", 2, $"CookedSoup#v{pot[2].variation}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(cursor: true); skill.Tick(s.W, s.Player, 0.1f);
  Check(skill.Status == SkillStatus.Running && SkillAwards(s).Count == 0 && AICraft.CreatedItems.Count == 0,
   "cook-skill: cursor residue does not grant Cooking XP or bonus food");

  // 3) Shared pot: taking another member's dish (FromOther / Clearout) grants Cooking XP to the taker (game rule).
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 0, rareCondValue: 0);
  var other = new AIAgent { Name = "other" }; AIAgent.All.Add(other);
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 2, CookedFoodCD.GetFoodVariation(ObjectID.Mushroom, ObjectID.Berry));
  var clearoutSel = new LifeSelection { Branch = "cook", Mode = "clearout", Item = "out", Where = "pot:CookingPot@2,0", RequestedCount = 2, MatchesGoal = false };
  c = s.Candidate(clearoutSel);
  Check(c != null && c.cook.FromOther && c.cook.Clearout, "cook-skill: clearout of other member's dish sets FromOther & Clearout");
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  awards = SkillAwards(s);
  Check(skill.Status == SkillStatus.Done && awards.Count == 1 && Math.Abs(awards[0].amount - 2f) < 1e-6f,
   "cook-skill: taking another member's dish from shared pot grants Cooking XP to the taking AI");

  // 4) Normal bonus food + UIActionSettled wait (no double XP/Facts during wait, completes once settled, survives pot disappearance during wait, and supports 1.5s timeout).
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 0); // 100% extra, 0% rare
  UnityEngine.Random.value = 0.0f;
  int plainVar = CookedFoodCD.GetFoodVariation(ObjectID.Mushroom, ObjectID.Berry);
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 3, plainVar);
  c = s.Candidate(s.Select("take", 3, $"CookedSoup#v{plainVar}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume();
  skill.Tick(s.W, s.Player, 0.1f);
  int factsAfterConfirm = skill.Facts.Count;
  Check(skill.Status == SkillStatus.Running && skill.ConfirmedReceived == 3 && skill.ResultStage == "received"
   && SkillAwards(s).Count == 1
   && AICraft.CreatedItems.Count == 1 && AICraft.CreatedItems[0].ObjectId == ObjectID.CookedSoup
   && AICraft.CreatedItems[0].Amount == 3 && AICraft.CreatedItems[0].Variation == plainVar,
   "cook-skill: normal bonus records receipt immediately, queues CreateItem, and waits for UIActionSettled");
  // Pot disappears while waiting for bonus settle; extra ticks must NOT fail or double-award XP/Facts.
  s.W.EntityManager.All.Remove(s.Pot2);
  skill.Tick(s.W, s.Player, 0.2f);
  Check(skill.Status == SkillStatus.Running && SkillAwards(s).Count == 1 && AICraft.CreatedItems.Count == 1 && skill.Facts.Count == factsAfterConfirm,
   "cook-skill: bonus settle wait does not fail if pot disappears and never double-awards");
  s.SettleQueued();
  skill.Tick(s.W, s.Player, 0.3f);
  Check(skill.Status == SkillStatus.Done && skill.ConfirmedReceived == 3 && SkillAwards(s).Count == 1 && skill.Facts.Count == factsAfterConfirm,
   "cook-skill: completes Done once UIActionSettled returns true without duplicating Facts");

  // 4b) Bonus settle 1.5s timeout fallback completes Done without duplicating award/Facts.
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 0);
  UnityEngine.Random.value = 0.0f;
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 2, plainVar);
  c = s.Candidate(s.Select("take", 2, $"CookedSoup#v{plainVar}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  int factsTimeout = skill.Facts.Count;
  Check(skill.Status == SkillStatus.Running, "cook-skill: bonus waits before timeout");
  skill.Tick(s.W, s.Player, 1.7f);
  Check(skill.Status == SkillStatus.Done && skill.ConfirmedReceived == 2 && SkillAwards(s).Count == 1 && skill.Facts.Count == factsTimeout,
   "cook-skill: bonus settle 1.5s timeout finishes Done without duplicating award or Facts");

  // 4c) COOK-C1 regression: cancelling during bonus settle wait preserves Clearout owed ledger and normal take receipt.
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 0);
  UnityEngine.Random.value = 0.0f;
  var otherCancel = new AIAgent { Name = "other-cancel" }; AIAgent.All.Add(otherCancel);
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 2, plainVar);
  var clearoutBonusSel = new LifeSelection { Branch = "cook", Mode = "clearout", Item = "out", Where = "pot:CookingPot@2,0", RequestedCount = 2, MatchesGoal = false };
  c = s.Candidate(clearoutBonusSel);
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  Check(skill.Status == SkillStatus.Running && skill.ConfirmedReceived == 2 && skill.ResultStage == "received"
   && AIShare.Owed.Count == 1 && AIShare.Owed[0].item == "CookedSoup" && AIShare.Owed[0].n == 2 && SkillAwards(s).Count == 1,
   "cook-skill C1: Clearout && !Keep records owed ledger and ConfirmedReceived before bonus settle");
  skill.Cleanup(s.W);
  Check(skill.ConfirmedReceived == 2 && skill.ResultStage == "received" && AIShare.Owed.Count == 1 && SkillAwards(s).Count == 1,
   "cook-skill C1: cancel during bonus settle preserves Clearout owed ledger and receipt");

  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 0);
  UnityEngine.Random.value = 0.0f;
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 3, plainVar);
  c = s.Candidate(s.Select("take", 3, $"CookedSoup#v{plainVar}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  skill.Cleanup(s.W);
  Check(skill.ConfirmedReceived == 3 && skill.ResultStage == "received" && SkillAwards(s).Count == 1,
   "cook-skill C1: cancel during bonus settle preserves normal take receipt");

  // 5) Rare flower (FlowerCD + Rare) upgrades bonus food to Rare even at 0% rare talent; Legendary + rare talent upgrades to Epic (both go through settle wait).
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 0);
  UnityEngine.Random.value = 0.0f;
  int flowerVar = CookedFoodCD.GetFoodVariation(ObjectID.RareFlower, ObjectID.Mushroom);
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 2, flowerVar);
  c = s.Candidate(s.Select("take", 2, $"CookedSoup#v{flowerVar}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  Check(skill.Status == SkillStatus.Running && AICraft.CreatedItems.Count == 1
   && AICraft.CreatedItems[0].ObjectId == ObjectID.CookedSoupRare && AICraft.CreatedItems[0].Amount == 2 && AICraft.CreatedItems[0].Variation == flowerVar,
   "cook-skill: rare flower ingredient upgrades extra dish to Rare even with 0% rare talent and waits to settle");
  s.SettleQueued(); skill.Tick(s.W, s.Player, 0.2f);
  Check(skill.Status == SkillStatus.Done && SkillAwards(s).Count == 1, "cook-skill: rare flower bonus completes Done after settle");

  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 100);
  UnityEngine.Random.value = 0.0f;
  int legVar = CookedFoodCD.GetFoodVariation(ObjectID.LegendaryIng, ObjectID.Mushroom);
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 2, legVar);
  c = s.Candidate(s.Select("take", 2, $"CookedSoup#v{legVar}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  Check(skill.Status == SkillStatus.Running && AICraft.CreatedItems.Count == 1
   && AICraft.CreatedItems[0].ObjectId == ObjectID.CookedSoupEpic && AICraft.CreatedItems[0].Amount == 2 && AICraft.CreatedItems[0].Variation == legVar,
   "cook-skill: legendary ingredient + rare talent upgrades extra dish to Epic and waits to settle");
  s.SettleQueued(); skill.Tick(s.W, s.Player, 0.2f);
  Check(skill.Status == SkillStatus.Done && SkillAwards(s).Count == 1, "cook-skill: legendary epic bonus completes Done after settle");

  // 6) Missing rareVersion/epicVersion on CookedFoodCD safely skips spawning without error (still awards XP, finishes immediately without bonus wait).
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 100, withVariants: false);
  UnityEngine.Random.value = 0.0f;
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 2, legVar);
  c = s.Candidate(s.Select("take", 2, $"CookedSoup#v{legVar}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  Check(skill.Status == SkillStatus.Done && SkillAwards(s).Count == 1 && AICraft.CreatedItems.Count == 0,
   "cook-skill: dish without rareVersion/epicVersion safely skips bonus spawn while granting XP");

  // 7) Entity RandomCD is used and its state advances when present on player (settles cleanly when bonus triggers).
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 50, withVariants: true, useRandomCd: true);
  uint stateBefore = s.W.EntityManager.GetComponentData<RandomCD>(s.Player).Value.state;
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 4, plainVar);
  c = s.Candidate(s.Select("take", 4, $"CookedSoup#v{plainVar}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume(); skill.Tick(s.W, s.Player, 0.1f);
  uint stateAfter = s.W.EntityManager.GetComponentData<RandomCD>(s.Player).Value.state;
  Check(skill.Status == SkillStatus.Running && stateAfter != stateBefore && SkillAwards(s).Count == 1 && AICraft.CreatedItems.Count > 0,
   "cook-skill: player RandomCD state advances on bonus roll and waits for settle");
  s.SettleQueued(); skill.Tick(s.W, s.Player, 0.2f);
  Check(skill.Status == SkillStatus.Done && SkillAwards(s).Count == 1, "cook-skill: RandomCD bonus completes Done after settle");

  // 8) COOK-C2 regression: mid-walk pickup of same dish + another member empties pot before take settles -> 0 XP, 0 bonus, Fail (no false credit).
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 1000, rareCondValue: 0);
  UnityEngine.Random.value = 0.0f;
  s.W.EntityManager.Set(s.Player, new LocalTransform { Position = new float3(-5, 0, 0) }); // > ChestReach so walk starts
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 2, plainVar);
  c = s.Candidate(s.Select("take", 2, $"CookedSoup#v{plainVar}", ""));
  AIWalkStep.Result = WalkStatus.Moving;
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f);
  // While walking, AI picks up 1 identical CookedSoup from ground into bag slot 5.
  s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player)[5] = Item(ObjectID.CookedSoup, 1, plainVar);
  AIWalkStep.Result = WalkStatus.Arrived;
  s.W.EntityManager.Set(s.Player, new LocalTransform { Position = new float3(1.5f, 0, 0) });
  skill.Tick(s.W, s.Player, 0.1f); // arrives & sends take (recaptures _beforeReceived = 1)
  Check(AICraft.Requests.Count == 1 && SkillAwards(s).Count == 0, "cook-skill C2: mid-walk pickup does not trigger XP before take settles");
  // Another member empties the pot before the queued take executes.
  pot[2] = default;
  s.Consume(); // moves 0, advances SettledTick to take's postedTick
  skill.Tick(s.W, s.Player, 0.2f);
  Check(skill.Status == SkillStatus.Failed && skill.ConfirmedReceived == 0 && SkillAwards(s).Count == 0 && AICraft.CreatedItems.Count == 0,
   "cook-skill C2: mid-walk identical pickup + emptied pot yields 0 XP, 0 bonus, and Failed");

  // 9) COOK-C2 preservation: concurrent automatic pot production (removed == 0, received == 2) still awards Cooking XP once.
  s = new Scene();
  SetupCookingSkillScene(s, extraEffectValue: 0, rareCondValue: 0);
  pot = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
  pot[2] = Item(ObjectID.CookedSoup, 5, plainVar);
  c = s.Candidate(s.Select("take", 2, $"CookedSoup#v{plainVar}", ""));
  skill = s.Skill(c);
  skill.Tick(s.W, s.Player, 0f); s.Consume();
  pot[2] = Item(ObjectID.CookedSoup, 5, plainVar); // pot concurrently produced +2 back to 5
  skill.Tick(s.W, s.Player, 0.1f);
  awards = SkillAwards(s);
  Check(skill.Status == SkillStatus.Done && skill.ConfirmedReceived == 2 && awards.Count == 1 && Math.Abs(awards[0].amount - 2f) < 1e-6f,
   "cook-skill C2: concurrent pot production (removed==0, received==2) preserves Cooking XP award");
 }

 static void PutUncappedAndCoCookChecks()
 {
  long clock = 100000;
  var prevClock = AICook.Clock;
  AICook.Clock = () => clock;
  try
  {
   AIVision.Visible = true; AIVision.VisibleAt = null;
   AIWalkStep.Result = WalkStatus.Arrived;
   AIApproach.BlockedStands.Clear(); AIApproach.WalkOnlyBlockedStands.Clear();
   AILife.ConfirmedWorkValue = 0;

   // T1: explicit count=6 single-batch put + countless put stops at cumulative 5
   var s = new Scene();
   var g6 = new AIGoal { kind = GoalKind.Cook, mode = "put", count = 6 };
   AIBrain.Goal = g6;
   var sel6 = Goal("put", 6, item: "Root#v7", second: "Mushroom#v2"); sel6.Goal = g6; sel6.MatchesGoal = true;
   AILife.GoalSel = sel6; AILife.GoalMode = "put";
   var r6 = AICook.ScriptRows(s.W, s.Player, s.O, "")[0];
   Check(r6.itemCount == 6, "T1: explicit put count=6 offers all 6 in one batch: " + r6.itemCount);
   var sk = s.Skill(r6); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f); s.Consume(); sk.Tick(s.W, s.Player, .2f);
   Check(sk.Status == SkillStatus.Done && sk.ConfirmedWork == 6, "T1: explicit put count=6 confirms 6 in one run");

   // T1b: count-omitted put respects cumulative ConfirmedWork <= 5 across clearout & offscreen memory paths
   s = new Scene();
   var potOff = s.Pot(10, 0); // offscreen pot
   Done(s, s.Pot1, 3, 102);   // finished different dish in Pot1 -> ClearoutRow candidate if not stopped
   AIVision.VisibleAt = tile => tile.x < 5;
   var g0 = new AIGoal { kind = GoalKind.Cook, mode = "put", count = 0 };
   AIBrain.Goal = g0;
   var sel0 = Goal("put", 0, item: "Root#v7", second: "Mushroom#v2"); sel0.Goal = g0; sel0.MatchesGoal = true; sel0.Where = "pot:CookingPot@2,0";
   AILife.GoalSel = sel0; AILife.GoalMode = "put";
   AILife.ConfirmedWorkValue = 0;
   var r0 = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
   Check(r0.itemCount == 5, "T1b: countless put starts at default 5");
   sk = s.Skill(r0); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f); s.Consume(); sk.Tick(s.W, s.Player, .2f);
   Check(sk.ConfirmedWork == 5, "T1b: first countless put confirms 5");
   AILife.ConfirmedWorkValue = 3;
   var rPart = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
   Check(rPart.itemCount == 2, "T1b: countless put with 3 confirmed offers only remaining 2 (5-3)");
   AILife.ConfirmedWorkValue = 5;
   var sel0Any = Goal("put", 0, item: "Root#v7", second: "Mushroom#v2"); sel0Any.Goal = g0; sel0Any.MatchesGoal = true;
   AILife.GoalSel = sel0Any;
   var rDone = AICook.ScriptRows(s.W, s.Player, s.O, "");
   var sel0Off = Goal("put", 0, item: "Root#v7", second: "Mushroom#v2", where: "pot:CookingPot@10,0"); sel0Off.Goal = g0; sel0Off.MatchesGoal = true;
   var exOffDone = AICook.ExactCandidate(s.W, s.Player, s.O, "", sel0Off);
   var apDone = AICook.EvaluateCookApproach(s.W, s.Player, s.O, g0, "", false, null, null);
   var cs = new CraftScriptState(1);
   var decDone = cs.Decide(Array.Empty<CraftRow>(), new CraftFacts { Now = 10f, Step = GoalKind.Cook, Mode = "put", StepKey = "t1b", Hp = 100, MaxHp = 100, Countless = true, Done = 5 }, CraftScriptParams.Default);
   Check(rDone.Count == 0 && exOffDone == null && !apDone.Eligible && decDone.Completed && !decDone.Blocked,
    "T1b: countless put at 5 confirmed suppresses clearout/offscreen walk/approach and completes cleanly");
   AIVision.VisibleAt = null;
   AILife.ConfirmedWorkValue = 0;

   // T2: split bag 2-step top-up with concurrent production + output-decrease consumption confirmation & drop rejection
   s = new Scene();
   var bag = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);
   bag[0] = Item(ObjectID.Mushroom, 4, 2); bag[3] = Item(ObjectID.Mushroom, 4, 2); bag[2] = Item(ObjectID.Berry, 10);
   var gSplit = new AIGoal { kind = GoalKind.Cook, mode = "put", count = 6 }; AIBrain.Goal = gSplit;
   var selSplit = Goal("put", 6, item: "Mushroom#v2", second: "Berry"); selSplit.Goal = gSplit; selSplit.MatchesGoal = true; selSplit.Where = "pot:CookingPot@2,0";
   AILife.GoalSel = selSplit; AILife.GoalMode = "put";
   var c1 = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
   Check(c1.itemCount == 4, "T2: split bag first batch offers 4");
   sk = s.Skill(c1); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f); s.Consume(); sk.Tick(s.W, s.Player, .2f);
   Check(sk.ConfirmedWork == 4, "T2: split bag first batch confirms 4");
   selSplit.RequestedCount = 2; AILife.GoalSel = selSplit;
   var c2 = AICook.ScriptRows(s.W, s.Player, s.O, "").Single();
   Check(c2.itemCount == 2 && c2.actionMode == "put", "T2: second batch tops up own cooking pot for remaining 2");
   sk = s.Skill(c2); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f); s.Consume();
   var pot2 = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
   pot2[0] = Item(ObjectID.Mushroom, 5, 2); pot2[1] = Item(ObjectID.Berry, 5); pot2[2] = Item(c2.cook.Output, 1, c2.cook.OutputVariation);
   sk.Tick(s.W, s.Player, .2f);
   Check(sk.Status == SkillStatus.Done && sk.ConfirmedWork == 2, "T2: top-up put confirms 2 through concurrent dish production");

   // T2b: output decreased (host took 2 while 1 cooked -> produced=0) still confirms via input consumption
   s = new Scene();
   pot2 = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
   pot2[0] = Item(ObjectID.Root, 3, 7); pot2[1] = Item(ObjectID.Mushroom, 3, 2); pot2[2] = Item(ObjectID.CookedSoup, 5, 301);
   s.Mine(s.Pot2, ObjectID.Root, 7, ObjectID.Mushroom, 2, 301);
   var cOutDec = s.Candidate(s.Select("put", 1, "Root#v7", "Mushroom#v2"));
   Check(cOutDec != null && cOutDec.itemCount == 1, "T2b: cooking pot with output allows top-up");
   sk = s.Skill(cOutDec); sk.Tick(s.W, s.Player, 0); s.Consume();
   // 1 dish cooks ([4,3]->[3,2], out 5->6) and host takes 2 (out 6->4, so produced==0!)
   pot2[0] = Item(ObjectID.Root, 3, 7); pot2[1] = Item(ObjectID.Mushroom, 2, 2); pot2[2] = Item(ObjectID.CookedSoup, 4, 301);
   sk.Tick(s.W, s.Player, .1f);
   Check(AICraft.Requests.Count == 1 && AICraft.Requests.Peek().ToSlot == 1, "T2b: slot 0 confirmed via slot 1 consumption even when output decreased (produced=0)");
   s.Consume(); sk.Tick(s.W, s.Player, .2f);
   Check(sk.Status == SkillStatus.Done && sk.ConfirmedWork == 1, "T2b: slot 1 confirmed via slot 0 consumption even when output decreased");

   // T2c: MoveOrDrop dropped on ground while 1 dish cooked + output decreased -> not confirmed, fails cleanly after UIActionSettled with no false ownership
   var (sDrop, aDrop, bDrop) = Two(); AICook.Clock = () => clock;
   pot2 = sDrop.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(sDrop.Pot2);
   pot2[0] = Item(ObjectID.Root, 3, 7); pot2[1] = Item(ObjectID.Mushroom, 3, 2); pot2[2] = Item(ObjectID.CookedSoup, 5, 301);
   sDrop.Mine(sDrop.Pot2, ObjectID.Root, 7, ObjectID.Mushroom, 2, 301);
   AIAgent.Cur = bDrop;
   var cDrop = sDrop.Candidate(sDrop.Select("put", 1, "Root#v7", "Mushroom#v2"));
   sk = sDrop.Skill(cDrop); sk.Tick(sDrop.W, sDrop.Player, 0);
   AICraft.Requests.Dequeue(); // simulate drop: bag -1, pot did NOT receive input0, meanwhile 1 dish cooked ([2,2], out 4)
   bag = sDrop.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(sDrop.Player); bag[1] = Item(ObjectID.Root, 9, 7);
   pot2[0] = Item(ObjectID.Root, 2, 7); pot2[1] = Item(ObjectID.Mushroom, 2, 2); pot2[2] = Item(ObjectID.CookedSoup, 4, 301);
   sk.Tick(sDrop.W, sDrop.Player, .1f);
   Check(AICraft.Requests.Count == 0 && sk.Status == SkillStatus.Running, "T2c: ground drop during cook+output-decrease is not confirmed before UIActionSettled");
   sDrop.SettleQueued();
   sk.Tick(sDrop.W, sDrop.Player, .2f);
   Check(sk.Status == SkillStatus.Failed && sk.ConfirmedWork == 0 && Mem(sDrop.Pot2, sDrop).rec == null,
    "T2c: once UIActionSettled completes with no pot addition, skill fails cleanly and clears false ownership");

   // T3: reversed co-cook on A's pot (var 301), A wait/take stays alive across repeated checks during B Putting, joint Mine after
   var (s3, a3, b3) = Two(); AICook.Clock = () => clock;
   pot2 = s3.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s3.Pot2);
   pot2[0] = Item(ObjectID.Root, 3, 7); pot2[1] = Item(ObjectID.Mushroom, 3, 2); pot2[2] = Item(ObjectID.CookedSoup, 1, 301);
   s3.W.EntityManager.Buffer(s3.Pot2, new CraftingTimerSlotBuffer { timeLeftToCraft = 6f });
   s3.Mine(s3.Pot2, ObjectID.Root, 7, ObjectID.Mushroom, 2, 301);
   Mem(s3.Pot2, s3).rec.AtMs = clock; Mem(s3.Pot2, s3).rec.BatchStartMs = clock;
   clock += 1000;
   AIAgent.Cur = b3;
   AILife.GoalSel = Goal("put", 4, item: "Mushroom#v2", second: "Root#v7"); AILife.GoalMode = "put";
   var cCo = AICook.ScriptRows(s3.W, s3.Player, s3.O, "").Single();
   Check(cCo.actionMode == "put" && cCo.itemCount == 4 && cCo.itemId == ObjectID.Mushroom && cCo.cook.A == ObjectID.Root && cCo.cook.B == ObjectID.Mushroom,
    "T3: reversed co-cook aligns physical slots (Root->0, Mushroom->1) while preserving goal itemId (Mushroom)");
   var skCo = s3.Skill(cCo); skCo.Tick(s3.W, s3.Player, 0); // B is now Putting == true!
   // While B is Putting, A evaluates wait & take 4 consecutive times on the same CraftScriptState -> all defer via CookPuttingWaitRule!
   AIAgent.Cur = a3;
   AILife.GoalSel = Goal("wait", 0); AILife.GoalMode = "wait"; AIBrain.Goal = new AIGoal { kind = GoalKind.Cook, mode = "wait" };
   AICook.ScriptFacts(s3.W, s3.Player, out _, out float leftWait, out string noteWait, out _, out _, out bool putWaitW);
   var csA = new CraftScriptState(1); csA.ByRule[CraftScriptState.CookWaitRule] = 1;
   bool wait4Ok = putWaitW;
   for (int k = 0; k < 4; k++)
   {
    var dW = csA.Decide(Array.Empty<CraftRow>(), new CraftFacts { Now = 10f + 2f * k, Step = GoalKind.Cook, Mode = "wait", StepKey = "a-wait", Hp = 100, MaxHp = 100, Countless = true, SmeltLeft = leftWait, CookNote = noteWait, CookPuttingWait = putWaitW }, CraftScriptParams.Default);
    if (dW.Rule != CraftScriptState.CookPuttingWaitRule || dW.Completed || dW.Blocked || csA.CookLookAgain != 0) wait4Ok = false;
   }
   AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take"; AIBrain.Goal = new AIGoal { kind = GoalKind.Cook, mode = "take", count = 3 };
   AICook.ScriptFacts(s3.W, s3.Player, out _, out float leftTake, out string noteTake, out _, out _, out bool putWaitT);
   var csAt = new CraftScriptState(1);
   bool take4Ok = putWaitT;
   for (int k = 0; k < 4; k++)
   {
    var dT = csAt.Decide(Array.Empty<CraftRow>(), new CraftFacts { Now = 10f + 2f * k, Step = GoalKind.Cook, Mode = "take", StepKey = "a-take", Hp = 100, MaxHp = 100, SmeltLeft = leftTake, CookNote = noteTake, CookPuttingWait = putWaitT }, CraftScriptParams.Default);
    if (dT.Rule != CraftScriptState.CookPuttingWaitRule || dT.Blocked || csAt.CookLookAgain != 0) take4Ok = false;
   }
   Check(wait4Ok && take4Ok, "T3: while B is Putting, A's wait and take defer via CookPuttingWaitRule across 4 consecutive checks without Stalled or early done");
   // Complete B's co-cook put
   AIAgent.Cur = b3; s3.Consume(); skCo.Tick(s3.W, s3.Player, .1f); s3.Consume(); skCo.Tick(s3.W, s3.Player, .2f);
   Check(skCo.Status == SkillStatus.Done && skCo.ConfirmedWork == 4 && pot2[0].amount == 7 && pot2[1].amount == 7,
    "T3: B co-cook confirms 4 and pot reaches [7,7]");
   // Both A and B are now joint Mine
   AIAgent.Cur = a3;
   AILife.GoalSel = Goal("wait", 0); AILife.GoalMode = "wait";
   var aWaitRows = AICook.ScriptRows(s3.W, s3.Player, s3.O, "");
   Check(aWaitRows.Count == 1 && aWaitRows[0].kind == "cookwait", "T3: A resumes cookwait as joint Mine after B co-cooked");

   // T3b: multi-variation cooking pot [Mushroom#v2, Mushroom#v3] matched by plain name "Mushroom"+"Mushroom"
   s = new Scene();
   bag = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Player);
   bag[0] = Item(ObjectID.Mushroom, 10, 2); bag[3] = Item(ObjectID.Mushroom, 4, 3);
   pot2 = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
   pot2[0] = Item(ObjectID.Mushroom, 2, 2); pot2[1] = Item(ObjectID.Mushroom, 2, 3);
   s.Mine(s.Pot2, ObjectID.Mushroom, 2, ObjectID.Mushroom, 3, 101);
   var cVar = s.Candidate(s.Select("put", 3, "Mushroom", "Mushroom"));
   Check(cVar != null && cVar.itemCount == 3 && cVar.cook.VarA == 2 && cVar.cook.VarB == 3 && cVar.cook.SlotA == 0 && cVar.cook.SlotB == 3,
    "T3b: multi-variation cooking pot selects exact (v2, v3) bag sources by pot slots");

   // T4: host (no record) cooking pot co-cook
   s = new Scene();
   pot2 = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s.Pot2);
   pot2[0] = Item(ObjectID.Root, 2, 7); pot2[1] = Item(ObjectID.Mushroom, 2, 2);
   var cHost = s.Candidate(s.Select("put", 3, "Root#v7", "Mushroom#v2"));
   Check(cHost != null && cHost.itemCount == 3, "T4: host cooking pot allows matching co-cook put");
   sk = s.Skill(cHost); sk.Tick(s.W, s.Player, 0); s.Consume(); sk.Tick(s.W, s.Player, .1f); s.Consume(); sk.Tick(s.W, s.Player, .2f);
   Check(sk.Status == SkillStatus.Done && sk.ConfirmedWork == 3 && pot2[0].amount == 5 && pot2[1].amount == 5, "T4: host pot co-cook confirms 3");

   // T5: different recipe rejected + joint Mine full take (with A observing BEFORE B confirm) records Taken + BatchStartMs across B fresh -> C co-cook -> B top-up
   var (s5, a5, b5) = Two(); AICook.Clock = () => clock;
   pot2 = s5.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s5.Pot2);
   pot2[0] = Item(ObjectID.Root, 2, 7); pot2[1] = Item(ObjectID.Mushroom, 2, 2);
   s5.Mine(s5.Pot2, ObjectID.Root, 7, ObjectID.Mushroom, 2, 301);
   Mem(s5.Pot2, s5).rec.AtMs = clock; Mem(s5.Pot2, s5).rec.BatchStartMs = clock;
   AIAgent.Cur = b5;
   AILife.GoalSel = Goal("put", 2, item: "Mushroom#v2", second: "Berry"); AILife.GoalMode = "put";
   Check(AICook.ScriptRows(s5.W, s5.Player, s5.O, "").Count == 0, "T5: different recipe on cooking pot emits neither put nor clearout");
   // Joint Mine B takes all 6 finished dishes: B Consume() -> A Observe BEFORE B confirm -> B confirm -> A LostNote still names B
   clock += 1000;
   AILife.GoalSel = Goal("put", 3, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
   var cB5 = AICook.ScriptRows(s5.W, s5.Player, s5.O, "").Single();
   var skB5 = s5.Skill(cB5); skB5.Tick(s5.W, s5.Player, 0); s5.Consume(); skB5.Tick(s5.W, s5.Player, .1f); s5.Consume(); skB5.Tick(s5.W, s5.Player, .2f);
   Done(s5, s5.Pot2, 6, 301);
   AILife.GoalSel = Goal("take", 6); AILife.GoalMode = "take";
   var cTakeB5 = AICook.ScriptRows(s5.W, s5.Player, s5.O, "").Single();
   Check(!cTakeB5.cook.FromOther && cTakeB5.cook.HasOtherOwner, "T5: joint Mine B has FromOther=false and HasOtherOwner=true");
   var skTB5 = s5.Skill(cTakeB5); skTB5.Tick(s5.W, s5.Player, 0); s5.Consume();
   // A observes BEFORE B's confirmation tick clears A's rec first!
   AIAgent.Cur = a5; AICook.Observe(s5.W, s5.Player, s5.O.pos, clock / 1000);
   Check(Mem(s5.Pot2, s5).rec == null, "T5: A's prior Observe cleared A's rec before B confirmed");
   // Now B confirms receipt -> NoteReceived uses x.HasOtherOwner to record Taken
   AIAgent.Cur = b5; skTB5.Tick(s5.W, s5.Player, .1f);
   AIAgent.Cur = a5; AILife.GoalSel = Goal("take", 3); AILife.GoalMode = "take";
   AICook.ScriptFacts(s5.W, s5.Player, out _, out _, out _, out string lostJoint, out bool toBagJoint);
   Check(lostJoint.StartsWith("B가 꺼내 가방에 가져감") && toBagJoint, "T5: joint Mine B full take (even when A observed first) records Taken so A gets B bag: " + lostJoint);
   // BatchStartMs: A old record -> pot empty -> B fresh (t0) -> C co-cook (t0+500) -> B top-up (t0+1000) -> B & C stay Mine, A dropped on Observe
   var (s5f, a5f, b5f) = Two(); AICook.Clock = () => clock;
   var c5f = new AIAgent { Name = "C" }; AIAgent.All.Add(c5f);
   AIAgent.Cur = c5f; AICook.Observe(s5f.W, s5f.Player, s5f.O.pos, clock / 1000);
   AIAgent.Cur = a5f;
   s5f.Mine(s5f.Pot2, ObjectID.Root, 7, ObjectID.Mushroom, 2, 301);
   Mem(s5f.Pot2, s5f).rec.AtMs = clock; Mem(s5f.Pot2, s5f).rec.BatchStartMs = clock;
   clock += 5000; long freshAt = clock;
   AIAgent.Cur = b5f; // Pot2 is empty right now -> B starts fresh batch at freshAt
   AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
   var cFresh = AICook.ScriptRows(s5f.W, s5f.Player, s5f.O, "").Single();
   var skFresh = s5f.Skill(cFresh); skFresh.Tick(s5f.W, s5f.Player, 0); s5f.Consume(); skFresh.Tick(s5f.W, s5f.Player, .1f); s5f.Consume(); skFresh.Tick(s5f.W, s5f.Player, .2f);
   Check(Mem(s5f.Pot2, s5f).rec.BatchStartMs == freshAt, "T5: B fresh batch records BatchStartMs=freshAt");
   clock += 500;
   AIAgent.Cur = c5f; // C co-cooks at freshAt+500 -> inherits BatchStartMs=freshAt
   AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
   var cC5 = AICook.ScriptRows(s5f.W, s5f.Player, s5f.O, "").Single();
   var skC5 = s5f.Skill(cC5); skC5.Tick(s5f.W, s5f.Player, 0); s5f.Consume(); skC5.Tick(s5f.W, s5f.Player, .1f); s5f.Consume(); skC5.Tick(s5f.W, s5f.Player, .2f);
   clock += 500;
   AIAgent.Cur = b5f; // B tops up at freshAt+1000 -> MUST preserve BatchStartMs=freshAt (NOT advance to freshAt+1000 and NOT reset to 0!)
   AILife.GoalSel = Goal("put", 1, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
   var cTopB = AICook.ScriptRows(s5f.W, s5f.Player, s5f.O, "").Single();
   var skTopB = s5f.Skill(cTopB); skTopB.Tick(s5f.W, s5f.Player, 0); s5f.Consume(); skTopB.Tick(s5f.W, s5f.Player, .1f); s5f.Consume(); skTopB.Tick(s5f.W, s5f.Player, .2f);
   Check(Mem(s5f.Pot2, s5f).rec.BatchStartMs == freshAt, "T5: B top-up preserves BatchStartMs=freshAt");
   // Verify Export/Import roundtrip preserves BatchStartMs
   var bExp = new AIMemory.Data(); AICook.Export(bExp);
   Check(bExp.potPutBatch.Length == 1 && bExp.potPutBatch[0] == freshAt, "T5: Export saves potPutBatch=freshAt");
   AIAgent.Cur = c5f;
   AILife.GoalSel = Goal("wait", 0); AILife.GoalMode = "wait";
   Check(AICook.ScriptRows(s5f.W, s5f.Player, s5f.O, "").Any(r => r.kind == "cookwait"), "T5: C remains joint Mine after B's top-up");
   AIAgent.Cur = a5f;
   AICook.Observe(s5f.W, s5f.Player, s5f.O.pos, clock / 1000);
   Check(Mem(s5f.Pot2, s5f).rec == null, "T5: A's stale prior-batch record is dropped on Observe even after B's top-up");

   // T6: settle on UI refuse, Export during Putting, 10s SeeRecord expiry, and Consume-before-confirm Cleanup with output decrease
   var (s6, a6, b6) = Two(); AICook.Clock = () => clock;
   pot2 = s6.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(s6.Pot2);
   pot2[0] = Item(ObjectID.Root, 2, 7); pot2[1] = Item(ObjectID.Mushroom, 2, 2);
   s6.Mine(s6.Pot2, ObjectID.Root, 7, ObjectID.Mushroom, 2, 301);
   Mem(s6.Pot2, s6).rec.AtMs = clock; Mem(s6.Pot2, s6).rec.BatchStartMs = clock;
   // (a) B co-cook UI refused -> rec restored to null
   AIAgent.Cur = b6; AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
   var cRef = AICook.ScriptRows(s6.W, s6.Player, s6.O, "").Single();
   var skRef = s6.Skill(cRef); AICraft.Refuse = true; skRef.Tick(s6.W, s6.Player, 0); AICraft.Refuse = false;
   Check(skRef.Status == SkillStatus.Failed && Mem(s6.Pot2, s6).rec == null, "T6a: co-cook UI refuse restores B rec to null");
   // (b) Export during Putting: A preserves prevRec (AtMs & BatchStartMs), B exports 0
   AIAgent.Cur = a6; AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
   var cExpA = AICook.ScriptRows(s6.W, s6.Player, s6.O, "").Single();
   var skExpA = s6.Skill(cExpA); skExpA.Tick(s6.W, s6.Player, 0);
   var expA = new AIMemory.Data(); AICook.Export(expA);
   Check(expA.potPutUnix.Length == 1 && expA.potPutUnix[0] == clock && expA.potPutBatch[0] == clock, "T6b: Export during A top-up Putting preserves A's prior confirmed record and BatchStartMs");
   skExpA.Cleanup(s6.W); AICraft.Requests.Clear();
   Check(Mem(s6.Pot2, s6).rec != null && !Mem(s6.Pot2, s6).rec.Putting && Mem(s6.Pot2, s6).rec.AtMs == clock && Mem(s6.Pot2, s6).rec.BatchStartMs == clock, "T6b: A cancel without send restores A's prior plain record");
   // (c) B Putting 10s expiry in SeeRecord with nothing added -> B rec becomes null (no false ownership)
   AIAgent.Cur = b6; AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
   var cExpB = AICook.ScriptRows(s6.W, s6.Player, s6.O, "").Single();
   var skExpB = s6.Skill(cExpB); skExpB.Tick(s6.W, s6.Player, 0);
   var expB = new AIMemory.Data(); AICook.Export(expB);
   Check(expB.potPutUnix.Length == 1 && expB.potPutUnix[0] == 0, "T6c: Export during new co-cooker B Putting writes 0");
   AIBody.Current = null; AICraft.Requests.Clear();
   clock += 11000;
   AICook.Observe(s6.W, s6.Player, s6.O.pos, clock / 1000);
   Check(Mem(s6.Pot2, s6).rec == null, "T6c: 10s expiry in SeeRecord settles unmoved co-cook Putting back to null");
   // (d) B sends slot 0 (1 item), 1 dish cooks + host takes 2 (out 5->4, produced==0), then Cleanup() BEFORE confirm tick -> Settle detects growth via opposite slot drop!
   pot2[0] = Item(ObjectID.Root, 3, 7); pot2[1] = Item(ObjectID.Mushroom, 3, 2); pot2[2] = Item(ObjectID.CookedSoup, 5, 301);
   AILife.GoalSel = Goal("put", 1, item: "Root#v7", second: "Mushroom#v2"); AILife.GoalMode = "put";
   var cPre = AICook.ScriptRows(s6.W, s6.Player, s6.O, "").Single();
   var skPre = s6.Skill(cPre); skPre.Tick(s6.W, s6.Player, 0);
   s6.Consume(); // [4,3], out=5
   pot2[0] = Item(ObjectID.Root, 3, 7); pot2[1] = Item(ObjectID.Mushroom, 2, 2); pot2[2] = Item(ObjectID.CookedSoup, 4, 301); // 1 cooked + host took 2 (produced==0)
   skPre.Cleanup(s6.W);
   Check(Mem(s6.Pot2, s6).rec != null && !Mem(s6.Pot2, s6).rec.Putting, "T6d: Consume + cook + output decrease before confirm tick + Cleanup keeps plain record via opposite-slot consumption");

   // T7: distance > 2 cooking pot progresses [5,5] -> [4,4], out=1 during approach walk -> refreshes baseline & succeeds
   s = new Scene();
   var farPot = s.Pot(5, 0);
   var farBuf = s.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(farPot);
   farBuf[0] = Item(ObjectID.Root, 5, 7); farBuf[1] = Item(ObjectID.Mushroom, 5, 2);
   AICook.Observe(s.W, s.Player, s.O.pos, clock / 1000);
   s.Mine(farPot, ObjectID.Root, 7, ObjectID.Mushroom, 2, 301);
   var selFar = s.Select("put", 2, "Root#v7", "Mushroom#v2"); selFar.Where = "pot:CookingPot@5,0";
   var cFar = s.Candidate(selFar);
   AIWalkStep.Result = WalkStatus.Moving;
   var skFar = s.Skill(cFar);
   skFar.Tick(s.W, s.Player, 0f);
   // While walking, 1 dish finishes: [5,5] -> [4,4], out=1
   farBuf[0] = Item(ObjectID.Root, 4, 7); farBuf[1] = Item(ObjectID.Mushroom, 4, 2); farBuf[2] = Item(ObjectID.CookedSoup, 1, 301);
   AIWalkStep.Result = WalkStatus.Arrived;
   s.W.EntityManager.Set(s.Player, new LocalTransform { Position = new float3(4, 0, 0) });
   skFar.Tick(s.W, s.Player, 1.0f); s.Consume(); skFar.Tick(s.W, s.Player, 1.1f); s.Consume(); skFar.Tick(s.W, s.Player, 1.2f);
   Check(skFar.Status == SkillStatus.Done && skFar.ConfirmedWork == 2 && farBuf[0].amount == 6 && farBuf[1].amount == 6,
    "T7: cooking progress during approach walk refreshes baseline and confirms 2 without false stale");

   // T8: offscreen 4 paths (ExactCandidate, ScriptRows, EvaluateCookApproach, ScriptFacts), live OtherPutting expiry (including wait/take recovery), and multi-variation rejection
   var (s8, a8, b8) = Two(); AICook.Clock = () => clock;
   var p1 = s8.Pot(1, 0); // Root#v7+Mushroom#v2
   var p3 = s8.Pot(3, 0); // empty
   var p4 = s8.Pot(4, 0); // Berry+Mushroom#v2 (different)
   var p5 = s8.Pot(5, 0); // Mushroom#v2+Mushroom#v3 (multi-variation)
   var b1 = s8.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(p1); b1[0] = Item(ObjectID.Root, 2, 7); b1[1] = Item(ObjectID.Mushroom, 2, 2);
   var b4 = s8.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(p4); b4[0] = Item(ObjectID.Berry, 2); b4[1] = Item(ObjectID.Mushroom, 2, 2);
   var buf5 = s8.W.EntityManager.GetBuffer<ContainedObjectsBuffer>(p5); buf5[0] = Item(ObjectID.Mushroom, 2, 2); buf5[1] = Item(ObjectID.Mushroom, 2, 3);
   AIAgent.Cur = a8; AICook.Observe(s8.W, s8.Player, s8.O.pos, clock / 1000); s8.Mine(p1, ObjectID.Root, 7, ObjectID.Mushroom, 2, 301);
   AIAgent.Cur = b8; AICook.Observe(s8.W, s8.Player, s8.O.pos, clock / 1000);
   AIVision.Visible = false;
   // Named matching pot p1 -> allowed by ExactCandidate, ScriptRows, EvaluateCookApproach
   var gMatch = new AIGoal { kind = GoalKind.Cook, mode = "put", count = 2 }; AIBrain.Goal = gMatch;
   AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2", where: "pot:CookingPot@1,0"); AILife.GoalMode = "put";
   var exMatch = AICook.ExactCandidate(s8.W, s8.Player, s8.O, "", AILife.GoalSel);
   var srMatch = AICook.ScriptRows(s8.W, s8.Player, s8.O, "");
   var apMatch = AICook.EvaluateCookApproach(s8.W, s8.Player, s8.O, gMatch, "", false, null, null);
   // Named different pot p4 -> rejected by all 3!
   AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2", where: "pot:CookingPot@4,0");
   var exDiff = AICook.ExactCandidate(s8.W, s8.Player, s8.O, "", AILife.GoalSel);
   var srDiff = AICook.ScriptRows(s8.W, s8.Player, s8.O, "");
   var apDiff = AICook.EvaluateCookApproach(s8.W, s8.Player, s8.O, gMatch, "", false, null, null);
   Check(exMatch != null && srMatch.Count == 1 && apMatch.Eligible
    && exDiff == null && srDiff.Count == 0 && !apDiff.Eligible,
    "T8: offscreen ExactCandidate/ScriptRows/EvaluateCookApproach agree on matching vs different cooking pot");
   // ScriptFacts(targetKey) with blocked stands: matching @1,0 reports no-way; different @4,0 and unspecified put @1,0 do not
   AIApproach.BlockedStands.Add(new int2(1, 0)); AIApproach.BlockedStands.Add(new int2(4, 0));
   AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2", where: "pot:CookingPot@1,0");
   AICook.ScriptFacts(s8.W, s8.Player, out _, out _, out string sfMatch, out _, out _, targetKey: "pot:CookingPot@1,0");
   AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2", where: "pot:CookingPot@4,0");
   AICook.ScriptFacts(s8.W, s8.Player, out _, out _, out string sfDiff, out _, out _, targetKey: "pot:CookingPot@4,0");
   AILife.GoalSel = Goal("put", 2, item: "", second: "", where: "pot:CookingPot@1,0");
   AICook.ScriptFacts(s8.W, s8.Player, out _, out _, out string sfOpen, out _, out _, targetKey: "pot:CookingPot@1,0");
   Check(sfMatch.Contains("솥 (1,0)로 갈 길 없음") && !sfDiff.Contains("솥 (4,0)로 갈 길 없음") && !sfOpen.Contains("솥 (1,0)로 갈 길 없음"),
    "T8: ScriptFacts(targetKey) reports no-way for matching cooking pot only (not different or unspecified-item cooking pot)");
   AIApproach.BlockedStands.Clear();
   // Multi-variation offscreen pot p5 [Mushroom#v2, Mushroom#v3] when bag only holds Mushroom#v2 x10 -> rejected by all 3 paths
   AILife.GoalSel = Goal("put", 2, item: "Mushroom", second: "Mushroom", where: "pot:CookingPot@5,0");
   Check(AICook.ExactCandidate(s8.W, s8.Player, s8.O, "", AILife.GoalSel) == null
    && AICook.ScriptRows(s8.W, s8.Player, s8.O, "").Count == 0
    && !AICook.EvaluateCookApproach(s8.W, s8.Player, s8.O, gMatch, "", false, null, null).Eligible,
    "T8: offscreen multi-variation cooking pot [v2,v3] rejected when bag lacks v3");
   // Unnamed put: empty pots (2,3) precede matching cooking pot (1), excluding different (4) and multi-var (5)
   AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2");
   var srOrder = AICook.ScriptRows(s8.W, s8.Player, s8.O, "");
   Check(srOrder.Count == 3 && srOrder[0].tile.x == 2 && srOrder[1].tile.x == 3 && srOrder[2].tile.x == 1,
    "T8: offscreen put orders empty pots (2,3) before matching cooking pot (1), excluding different/unmatched pots: " + string.Join(",", srOrder.Select(r => r.tile.x)));
   // Live OtherPutting blocks p1 offscreen for put, then unlocks after 11s without re-observe
   AIAgent.Cur = a8; Mem(p1, s8).rec.Putting = true; Mem(p1, s8).rec.AtMs = clock;
   AIAgent.Cur = b8; AILife.GoalSel = Goal("put", 2, item: "Root#v7", second: "Mushroom#v2", where: "pot:CookingPot@1,0");
   bool blockedPutting = AICook.ExactCandidate(s8.W, s8.Player, s8.O, "", AILife.GoalSel) == null
    && !AICook.EvaluateCookApproach(s8.W, s8.Player, s8.O, gMatch, "", false, null, null).Eligible;
   clock += 11000;
   bool allowedAfterExpire = AICook.ExactCandidate(s8.W, s8.Player, s8.O, "", AILife.GoalSel) != null
    && AICook.EvaluateCookApproach(s8.W, s8.Player, s8.O, gMatch, "", false, null, null).Eligible;
   Check(blockedPutting && allowedAfterExpire, "T8: offscreen live OtherPutting blocks put and unlocks immediately after 10s expiry without re-observe");
   // Offscreen wait/take recovery after observing p1 while B was Putting: stale avoidUse.Putting must clear once B Putting expires!
   AIVision.Visible = true;
   AIAgent.Cur = a8; Mem(p1, s8).rec.Putting = false; Mem(p1, s8).rec.AtMs = clock; Mem(p1, s8).rec.BatchStartMs = clock;
   AIAgent.Cur = b8; AICook.Observe(s8.W, s8.Player, s8.O.pos, clock / 1000);
   AILife.GoalSel = Goal("put", 1, item: "Root#v7", second: "Mushroom#v2", where: "pot:CookingPot@1,0"); AILife.GoalMode = "put";
   var skB8 = s8.Skill(AICook.ScriptRows(s8.W, s8.Player, s8.O, "").Single()); skB8.Tick(s8.W, s8.Player, 0); // B is now Putting on p1
   AIAgent.Cur = a8; AICook.Observe(s8.W, s8.Player, s8.O.pos, clock / 1000); // A snapshots m.avoidUse.Putting == true!
   AIVision.Visible = false;
   var gWait8 = new AIGoal { kind = GoalKind.Cook, mode = "wait" }; AIBrain.Goal = gWait8;
   AILife.GoalSel = Goal("wait", 0, where: "pot:CookingPot@1,0"); AILife.GoalMode = "wait";
   AICook.ScriptFacts(s8.W, s8.Player, out _, out _, out _, out _, out _, out bool offPutWaitLive);
   bool offWaitBlockedLive = AICook.ScriptRows(s8.W, s8.Player, s8.O, "").Count == 0
    && !AICook.EvaluateCookApproach(s8.W, s8.Player, s8.O, gWait8, "", false, null, null).Eligible;
   clock += 11000; // B's Putting expires without A re-observing p1!
   AICook.ScriptFacts(s8.W, s8.Player, out _, out _, out _, out _, out _, out bool offPutWaitExpired);
   bool offWaitRecovered = AICook.ScriptRows(s8.W, s8.Player, s8.O, "").Count == 1
    && AICook.EvaluateCookApproach(s8.W, s8.Player, s8.O, gWait8, "", false, null, null).Eligible;
   Check(offPutWaitLive && offWaitBlockedLive && !offPutWaitExpired && offWaitRecovered,
    "T8: offscreen wait/take defers while B Putting is live, then recovers walk/approach immediately after B Putting expires without re-observe");
  }
  finally
  {
   AICook.Clock = prevClock;
   AIVision.Visible = true; AIVision.VisibleAt = null;
   AIWalkStep.Result = WalkStatus.Arrived;
   AIApproach.BlockedStands.Clear(); AIApproach.WalkOnlyBlockedStands.Clear();
   AILife.ConfirmedWorkValue = 0; AILife.GoalSel = null; AILife.GoalMode = "";
   AIBrain.Goal = new AIGoal();
  }
 }
}
