using Unity.Entities;
// A use goal's one row (AIInventory.ScriptUseRow) and its InventorySkill run on the fake bag. The body's written input is the
// boundary: Sent passes what a tick's BodyInput would put into the ClientInput (its slot and buttons) to the skill the way
// AIBody.NoteEmittedPrimary does; Suppressed is a written input whose button was cleared (a dropped frame, the rotate shield).
static partial class Program {
static void Sent(InventorySkill s,BodyInput bi)=>s.NoteUseEmitted(bi.slot,bi.primary,bi.secondary);
static void Suppressed(InventorySkill s,BodyInput bi)=>s.NoteUseEmitted(bi.slot,false,false);
static AIGoal UseGoal(World w,Entity p,ObjectID item,int slot=-1,int count=1){var g=new AIGoal{kind=GoalKind.Use,item=item,slot=slot,count=count};Goal(w,p,g);AIExperience.Meals=0;AICraft.RefuseQueue=false;return g;}
static AIInventoryMove UseRow(World w,Entity p,out string why){var c=AIInventory.ScriptUseRow(w,p,out why);return c?.inventory;}
static void UseGoalCases(){
 // the row: a named slot, the first carried slot, the absence reasons
 var(w,p,b)=Setup();b[13]=Item(ObjectID.Mushroom,0,2);b[20]=Item(ObjectID.Mushroom,0,3);b[12]=Item(ObjectID.Wood,0,5);
 UseGoal(w,p,ObjectID.Mushroom);var m=UseRow(w,p,out var why);
 Check(m!=null&&m.from==13&&m.to==0&&m.goal!=null&&why==null,"U row: no slot named -> the first carried slot holding the item, an empty hotbar slot");
 UseGoal(w,p,ObjectID.Mushroom,20);m=UseRow(w,p,out why);Check(m!=null&&m.from==20,"U row: the named slot is the source");
 UseGoal(w,p,ObjectID.Mushroom,12);m=UseRow(w,p,out why);Check(m==null&&why!=null&&why.Contains("지정한")&&why.Contains("Wood"),"U row: the named slot holding another item -> that fact, no row ("+why+")");
 UseGoal(w,p,ObjectID.Mushroom,55);m=UseRow(w,p,out why);Check(m==null&&why!=null&&why.Contains("가방·파우치 칸이 아님"),"U row: a named slot outside the carried slots -> that fact");
 UseGoal(w,p,ObjectID.Guitar);m=UseRow(w,p,out why);Check(m==null&&why=="가방·파우치에 Guitar이 없음","U row: the item not carried -> that fact, no chest looked at");
 UseGoal(w,p,ObjectID.Wood);m=UseRow(w,p,out why);Check(m==null&&why!=null&&why.Contains(AIInventoryRules.InvalidUseCorePhrase)&&why.Contains("자동 식사로도 먹지 않음")&&why.Contains("배고픔 안내"),"U row: carried non-usable item -> clear invalid-use reason ("+why+")");
 UseGoal(w,p,ObjectID.Wood,13);m=UseRow(w,p,out why);Check(m==null&&why!=null&&why.Contains(AIInventoryRules.InvalidUseCorePhrase),"U row: non-usable item with slot mismatch -> invalid-use reason beats slot mismatch ("+why+")");
 b[12]=default;
 UseGoal(w,p,ObjectID.Wood);m=UseRow(w,p,out why);Check(m==null&&why!=null&&why.Contains(AIInventoryRules.InvalidUseCorePhrase)&&!why.Contains("가방·파우치에"),"U row: uncarried non-usable item -> invalid-use reason beats not-in-bag ("+why+")");
 UseGoal(w,p,ObjectID.CopperSword);m=UseRow(w,p,out why);Check(m==null&&why!=null&&why.Contains(AIInventoryRules.InvalidUseCorePhrase)&&why.Contains("도구·무기")&&!why.Contains("배고픔 안내"),"U row: uncarried weapon -> tool/weapon invalid-use reason without hunger hint ("+why+")");
 b[12]=Item(ObjectID.UnknownThing,0,1);
 UseGoal(w,p,ObjectID.UnknownThing);m=UseRow(w,p,out why);Check(m==null&&why!=null&&why.Contains("물품 정보를 확인할 수 없어")&&!why.Contains(AIInventoryRules.InvalidUseCorePhrase),"U row: null ObjectInfo item -> unknown-info message, never confirmed non-usable ("+why+")");
 b[12]=Item(ObjectID.Wood,0,5);
 Goal(w,p,new(){kind=GoalKind.Hold,item=ObjectID.Mushroom});m=UseRow(w,p,out why);Check(m==null&&why==null,"U row: another goal -> no row and no reason");
 (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);b[12]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 Check(m!=null&&m.from==3&&m.to==3,"U row: an item already in the hotbar is used in place (its own slot first)");

 // swap not seen within 3 s: one request, no use input, failed
 (w,p,b)=Setup();b[12]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 var s=new InventorySkill(m);s.Start(w,p,0);var bi=s.Tick(w,p,0);bool input=bi.primary||bi.secondary;bi=s.Tick(w,p,2.9f);input|=bi.primary||bi.secondary;
 Check(s.Status==SkillStatus.Running&&AICraft.Requests.Count==1,"U swap: the hotbar swap is asked once and waits up to 3 s");
 bi=s.Tick(w,p,3.1f);input|=bi.primary||bi.secondary;
 Check(s.Status==SkillStatus.Failed&&s.Reason==InventorySkill.UseSwapUnseen&&AICraft.Requests.Count==1&&!input&&!s.UseInputSent&&AIExperience.Meals==0,"U swap unseen over 3 s: request 1, use input 0, failed 1 ("+s.Reason+")");
 (w,p,b)=Setup();b[12]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);AICraft.RefuseQueue=true;
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);AICraft.RefuseQueue=false;
 Check(s.Status==SkillStatus.Failed&&s.Reason=="교환 요청 큐에 넣지 못함","U swap: a refused queue fails at once");

 // the swap it holds, told while it is in place and the use runs
 (w,p,b)=Setup();b[12]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom,12);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);var held0=s.UseSwap(w,p);b[0]=b[12];b[12]=default;s.Tick(w,p,0.1f);var held1=s.UseSwap(w,p);b[12]=b[0];b[0]=default;var held2=s.UseSwap(w,p);
 Check(held0==(-1,-1)&&held1==(12,0)&&held2==(-1,-1),"U swap: the two slots are told only while the item is in the hotbar for the running use ("+held0+held1+held2+")");

 // a decrease before the real input is not the use; the secondary input then 1 -> 0 is
 (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);bi=s.Tick(w,p,0);b[3]=Item(ObjectID.Mushroom,0,1);bi=s.Tick(w,p,0.2f);
 Check(s.Status==SkillStatus.Running&&!bi.secondary&&s.ConfirmedWork==0&&AIExperience.Meals==0,"U before input: 2 -> 1 is no completion and no meal");
 bi=s.Tick(w,p,0.5f);Check(bi.secondary&&bi.slot==3&&!s.UseInputSent,"U input: the secondary held on the slot is asked, not yet sent");
 Sent(s,bi);Check(s.UseInputSent&&s.Status==SkillStatus.Running,"U input: the written input with the slot and the secondary down is the sent input");
 b[3]=default;bi=s.Tick(w,p,0.7f);
 Check(s.Status==SkillStatus.Done&&s.ConfirmedWork==1&&AIExperience.Meals==1&&!bi.secondary&&AIInventory.Delivered(AIGoals.Goal),"U consumed: 1 -> 0 after the real secondary input completes once (confirmed 1, one meal, no input on that tick)");

 // sent and no decrease in 8 s: failed (decrease not seen), no completion
 (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);bi=s.Tick(w,p,0.5f);Sent(s,bi);s.Tick(w,p,4.5f);bool pending=s.Observations.Exists(o=>o.Key=="inventory-use-sent-pending");s.Tick(w,p,8.5f);
 Check(s.Status==SkillStatus.Failed&&s.Reason.Contains("감소를 관측하지 못함")&&s.ConfirmedWork==0&&AIExperience.Meals==0&&!AIInventory.Delivered(AIGoals.Goal)&&pending,"U sent, no decrease: failed (decrease not seen), no completion ("+s.Reason+")");
 // asked but never written with its button: no input
 (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);bi=s.Tick(w,p,0.5f);Suppressed(s,bi);s.NoteUseEmitted(4,false,true);s.Tick(w,p,4.5f);bool unsent=s.Observations.Exists(o=>o.Key=="inventory-use-unsent");s.Tick(w,p,8.5f);
 Check(s.Status==SkillStatus.Failed&&s.Reason.StartsWith(InventorySkill.UseNotSent)&&!s.UseInputSent&&unsent,"U not sent: a cleared button or another held slot is no input; failed (no input), the 4 s note says not sent");
 // sent, then the count cannot be read at the limit: result unknown
 (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);bi=s.Tick(w,p,0.5f);Sent(s,bi);w.IsCreated=false;s.Tick(w,p,8.5f);w.IsCreated=true;
 Check(s.Status==SkillStatus.Done&&s.ConfirmedWork==0&&AIExperience.Meals==0,"U sent, count unreadable at the limit: done with no confirmed work (result unknown)");
 // the item gone from the slot before the input: no input, failed
 (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,1);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);b[3]=default;s.Tick(w,p,0.2f);
 Check(s.Status==SkillStatus.Failed&&s.Reason.Contains("사용 입력 전에")&&AIExperience.Meals==0,"U target gone before the input: failed with that reason, no completion");

 // an instrument: 0.3 -> 0.7 s skips the input time; a cleared button is no input; a real primary is result unknown
 (w,p,b)=Setup();b[5]=Item(ObjectID.Guitar);UseGoal(w,p,ObjectID.Guitar);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);var b1=s.Tick(w,p,0.3f);var b2=s.Tick(w,p,0.7f);s.Tick(w,p,1.0f);
 Check(!b1.primary&&!b2.primary&&s.Status==SkillStatus.Failed&&s.Reason.StartsWith(InventorySkill.UseNotSent)&&!s.Facts.Exists(f=>f.Contains("보냄"))&&!s.Reason.Contains("보냄"),"U instrument 0.3 -> 0.7 s: no primary, 'sent' 0, failed 1");
 (w,p,b)=Setup();b[5]=Item(ObjectID.Guitar);UseGoal(w,p,ObjectID.Guitar);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);bi=s.Tick(w,p,0.5f);Suppressed(s,bi);s.Tick(w,p,1.0f);
 Check(bi.primary&&s.Status==SkillStatus.Failed&&s.Reason.StartsWith(InventorySkill.UseNotSent)&&!s.UseInputSent,"U instrument input suppressed: 'sent' 0, failed 1");
 (w,p,b)=Setup();b[5]=Item(ObjectID.Guitar);UseGoal(w,p,ObjectID.Guitar);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);bi=s.Tick(w,p,0.5f);Sent(s,bi);s.Tick(w,p,1.0f);
 Check(s.Status==SkillStatus.Done&&s.ConfirmedWork==0&&s.UseInputSent&&!AIInventory.Delivered(AIGoals.Goal),"U instrument with a real primary: done, confirmed 0 (result unknown), no completion");
 // a cast item not consumed (leash): the real secondary, then whatever the count does, result unknown
 (w,p,b)=Setup();b[2]=Item(ObjectID.Leash);UseGoal(w,p,ObjectID.Leash);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);bi=s.Tick(w,p,0.5f);Sent(s,bi);b[2]=default;s.Tick(w,p,1f);bool still=s.Status==SkillStatus.Running;s.Tick(w,p,8.5f);
 Check(bi.secondary&&still&&s.Status==SkillStatus.Done&&s.ConfirmedWork==0,"U leash with a real secondary: a decrease is not counted; done, confirmed 0 (result unknown)");

 // non-gear/non-tool hotbar slot preferred over hand gear; after consumption, restore swap is asked once, Completed waits until restore ends
 (w,p,b)=Setup();b[0]=Item(ObjectID.CopperSword);for(int i=1;i<10;i++)b[i]=Item(ObjectID.Wood,0,5);b[12]=Item(ObjectID.Mushroom,0,2);
 UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 Check(m!=null&&m.from==12&&m.to==1&&m.beforeTo.objectID==ObjectID.Wood,"U row: full hotbar prefers non-gear/non-tool slot over hand weapon (to="+(m?.to)+")");
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);bi=s.Tick(w,p,0.6f);Sent(s,bi);b[1]=Item(ObjectID.Mushroom,0,1);s.Tick(w,p,0.8f);
 Check(s.Status==SkillStatus.Running&&s.ConfirmedWork==1&&AICraft.Requests.Count==2&&!AIInventory.Delivered(AIGoals.Goal)&&s.Facts.Exists(f=>f.Contains("원래 핫바 복원 교환 요청")),
  "U restore pending: consumption confirms work=1, posts restore swap once, does not mark Completed before restore");
 Swap(w,m);s.Tick(w,p,0.9f);
 Check(s.Status==SkillStatus.Done&&s.Reason.Contains("원래 핫바 복원 확인")&&AIInventory.Delivered(AIGoals.Goal)&&b[1].objectID==ObjectID.Wood&&b[12].objectID==ObjectID.Mushroom&&b[12].amount==1&&AICraft.Requests.Count==2,
  "U restore confirmed: both slots restored completes once with restore confirmation ("+s.Reason+")");

 // restore unconfirmed over 3 s: ends Done with unconfirmed note, no retry, Completed recorded
 (w,p,b)=Setup();for(int i=0;i<10;i++)b[i]=Item(ObjectID.CopperSword);b[12]=Item(ObjectID.Mushroom,0,2);
 UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 Check(m!=null&&m.from==12&&m.to==0&&m.beforeTo.objectID==ObjectID.CopperSword,"U row: all-gear hotbar falls back to slot 0");
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);bi=s.Tick(w,p,0.6f);Sent(s,bi);b[0]=Item(ObjectID.Mushroom,0,1);s.Tick(w,p,0.8f);
 s.Tick(w,p,3.7f);bool stillRestoring=s.Status==SkillStatus.Running;s.Tick(w,p,3.9f);
 Check(stillRestoring&&s.Status==SkillStatus.Done&&s.ConfirmedWork==1&&s.Reason.Contains("원래 핫바 복원 미확인")&&AIInventory.Delivered(AIGoals.Goal)&&AICraft.Requests.Count==2,
  "U restore timeout 3 s: ends Done with unconfirmed note, no retry, Completed recorded ("+s.Reason+")");

 // cancel during restore preserves confirmed consumption and marks Completed once
 (w,p,b)=Setup();b[0]=Item(ObjectID.CopperSword);for(int i=1;i<10;i++)b[i]=Item(ObjectID.Wood,0,5);b[12]=Item(ObjectID.Mushroom,0,2);
 UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);bi=s.Tick(w,p,0.6f);Sent(s,bi);b[1]=Item(ObjectID.Mushroom,0,1);s.Tick(w,p,0.8f);
 bool beforeCancelDelivered=AIInventory.Delivered(AIGoals.Goal);
 s.Status=SkillStatus.Cancelled;s.Reason="전투 시작";s.Cleanup(w);
 Check(!beforeCancelDelivered&&s.ConfirmedWork==1&&s.Reason.Contains("원래 핫바 복원 확인 전에 끝남")&&AIInventory.Delivered(AIGoals.Goal)&&AICraft.Requests.Count==2&&!s.Reason.Contains("되돌리기 요청"),
  "U cancel during restore: preserves ConfirmedWork=1 and records Completed once on Cleanup ("+s.Reason+")");

 // a use cut off: the swap back is asked once when the hotbar swap is in place or not processed yet
 {
  const string askedBack=" · 원래 핫바로 되돌리기 요청함";
  InventorySkill Use(bool fullHotbar=true)
  {
   (w,p,b)=Setup();if(fullHotbar){b[0]=Item(ObjectID.CopperSword);for(int i=1;i<10;i++)b[i]=Item(ObjectID.Wood,0,5);}
   b[12]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
   var u=new InventorySkill(m);u.Start(w,p,0);return u;
  }
  void Cut(InventorySkill u){u.Status=SkillStatus.Cancelled;u.Reason="전투 시작";u.Cleanup(w);}
  bool Back(int count)=>AICraft.Requests.Count==count&&AICraft.Requests[count-1].mode=="swap"&&AICraft.Requests[count-1].from==12&&AICraft.Requests[count-1].to==1;

  s=Use();s.Tick(w,p,0);Swap(w,m);AICraft.SettledTick=AICraft.NextTick;s.Tick(w,p,0.1f);Cut(s);bool once=Back(2);s.Cleanup(w);
  Check(once&&AICraft.Requests.Count==2&&s.Reason.Contains("보내기 전")&&s.Reason.Contains(askedBack),"U cut after the swap: the swap back is asked once ("+s.Reason+")");
  s=Use();s.Tick(w,p,0);Cut(s);
  Check(Back(2)&&s.Reason.EndsWith(askedBack),"U cut before the swap is processed: the swap back is queued behind it ("+s.Reason+")");
  s=Use();s.Tick(w,p,0);AICraft.SettledTick=AICraft.NextTick;Cut(s);
  Check(AICraft.Requests.Count==1&&!s.Reason.Contains("되돌리기"),"U cut after a processed request that swapped nothing: no swap back");
  s=Use();Cut(s);
  Check(AICraft.Requests.Count==0&&!s.Reason.Contains("되돌리기"),"U cut before the swap is asked: no request");
  s=Use(false);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);Cut(s);
  Check(AICraft.Requests.Count==2&&AICraft.Requests[1].mode=="swap"&&AICraft.Requests[1].from==12&&AICraft.Requests[1].to==0&&s.Reason.Contains(askedBack),"U cut with an originally empty hotbar still holding remaining items: restores remaining stack back to source slot");
  s=Use(false);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);b[0]=default;Cut(s);
  Check(AICraft.Requests.Count==1&&!s.Reason.Contains("되돌리기"),"U cut with an originally empty hotbar that is now empty: no swap back");
  s=Use();s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);b[1]=Item(ObjectID.CopperOre,0,3);Cut(s);
  Check(AICraft.Requests.Count==1&&b[1].objectID==ObjectID.CopperOre,"U cut with another item in the hotbar slot: it is not pushed out");
  s=Use();s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);AICraft.RefuseQueue=true;Cut(s);AICraft.RefuseQueue=false;
  Check(AICraft.Requests.Count==1&&s.Reason.EndsWith(" · 원래 핫바로 되돌리기 요청을 넣지 못함"),"U cut with a refused queue: the end says the swap back was not asked ("+s.Reason+")");
  s=Use();s.Tick(w,p,0);s.Tick(w,p,3.1f);s.Cleanup(w);
  Check(s.Status==SkillStatus.Failed&&Back(2)&&s.Reason==InventorySkill.UseSwapUnseen+askedBack&&s.ResolveFailure().Shape==InventorySkill.UseSwapUnseenShape+askedBack,"U swap unseen over 3 s and still waiting: failed, the swap back is asked ("+s.ResolveFailure().Shape+")");
 }

 // auto-pickup puts another item into the emptied hotbar before EndUse: skip restore swap (never push new item out)
 (w,p,b)=Setup();b[0]=Item(ObjectID.CopperSword);for(int i=1;i<10;i++)b[i]=Item(ObjectID.Wood,0,5);b[12]=Item(ObjectID.Mushroom,0,1);
 UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);bi=s.Tick(w,p,0.6f);Sent(s,bi);b[1]=Item(ObjectID.CopperOre,0,3);s.Tick(w,p,0.8f);
 Check(s.Status==SkillStatus.Done&&s.ConfirmedWork==1&&AICraft.Requests.Count==1&&AIInventory.Delivered(AIGoals.Goal)&&b[1].objectID==ObjectID.CopperOre,
  "U restore skipped when unrelated auto-pickup occupies hotbar slot ("+s.Reason+")");

 // same-ID restore requires both UIActionSettled and cross-matched amounts (rejected swap stays unconfirmed)
 (w,p,b)=Setup();for(int i=0;i<10;i++)b[i]=Item(ObjectID.Mushroom,0,5);b[12]=Item(ObjectID.Mushroom,0,2);
 UseGoal(w,p,ObjectID.Mushroom,12);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);bi=s.Tick(w,p,0.6f);Sent(s,bi);b[0]=Item(ObjectID.Mushroom,0,1);s.Tick(w,p,0.8f);
 AICraft.SettledTick=AICraft.NextTick;s.Tick(w,p,1.0f);bool rejectedNotConfirmed=s.Status==SkillStatus.Running;
 Swap(w,m);s.Tick(w,p,1.1f);
 Check(rejectedNotConfirmed&&s.Status==SkillStatus.Done&&s.Reason.Contains("원래 핫바 복원 확인")&&b[0].amount==5&&b[12].amount==1,
  "U same-ID restore: settled without swapped amounts stays Running; swapped amounts + settled confirms ("+s.Reason+")");

 // a cancel before and after the input: the end says which
 (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);s.Tick(w,p,0.2f);s.Status=SkillStatus.Cancelled;s.Reason="전투 시작";s.Cleanup(w);
 Check(!s.UseInputSent&&s.Reason.StartsWith("전투 시작")&&s.Reason.Contains("보내기 전"),"U cancel before the input: not sent, the end says so");
 (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);bi=s.Tick(w,p,0.5f);Sent(s,bi);s.Status=SkillStatus.Cancelled;s.Reason="전투 시작";s.Cleanup(w);
 Check(s.UseInputSent&&s.ConfirmedWork==0&&s.Reason.Contains("보낸 뒤"),"U cancel after the input: sent stays true, confirmed 0, the end says so");

 // multi-count continuous consumption: 1 swap in, consecutive consumes with 0.15s release gap, 1 restore out
 (w,p,b)=Setup();b[0]=Item(ObjectID.CopperSword);for(int i=1;i<10;i++)b[i]=Item(ObjectID.Wood,0,5);b[12]=Item(ObjectID.Mushroom,0,5);
 UseGoal(w,p,ObjectID.Mushroom,-1,3);m=UseRow(w,p,out why);
 Check(m!=null&&m.from==12&&m.to==1&&m.count==3,"U multi-count row: targets count=3 from slot 12");
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);
 bi=s.Tick(w,p,0.6f);Sent(s,bi);b[1]=Item(ObjectID.Mushroom,0,4);bi=s.Tick(w,p,0.8f);
 bool after1=s.Status==SkillStatus.Running&&s.ConfirmedWork==1&&!s.UseInputSent&&!bi.secondary;
 bi=s.Tick(w,p,0.9f);bool duringGap=!bi.secondary;
 bi=s.Tick(w,p,1.0f);Sent(s,bi);b[1]=Item(ObjectID.Mushroom,0,3);bi=s.Tick(w,p,1.2f);
 bool after2=s.Status==SkillStatus.Running&&s.ConfirmedWork==2&&!s.UseInputSent&&!bi.secondary;
 bi=s.Tick(w,p,1.4f);Sent(s,bi);b[1]=Item(ObjectID.Mushroom,0,2);s.Tick(w,p,1.6f);
 bool restoring3=s.Status==SkillStatus.Running&&s.ConfirmedWork==3&&!s.UseInputSent&&AICraft.Requests.Count==2;
 Swap(w,m);s.Tick(w,p,1.7f);
 Check(after1&&duringGap&&after2&&restoring3&&s.Status==SkillStatus.Done&&s.ConfirmedWork==3&&AIExperience.Meals==3&&b[1].objectID==ObjectID.Wood&&b[12].objectID==ObjectID.Mushroom&&b[12].amount==2&&AICraft.Requests.Count==2,
  "U multi-count full hotbar: 1 swap in, 3 consecutive consumes with release gap, 1 restore out ("+s.Reason+")");

 // multi-count with empty hotbar: remaining stack is restored back to original bag slot
 (w,p,b)=Setup();b[12]=Item(ObjectID.Mushroom,0,5);
 UseGoal(w,p,ObjectID.Mushroom,12,3);m=UseRow(w,p,out why);
 s=new InventorySkill(m);s.Start(w,p,0);s.Tick(w,p,0);Swap(w,m);s.Tick(w,p,0.1f);
 bi=s.Tick(w,p,0.6f);Sent(s,bi);b[0]=Item(ObjectID.Mushroom,0,4);s.Tick(w,p,0.8f);
 bi=s.Tick(w,p,1.0f);Sent(s,bi);b[0]=Item(ObjectID.Mushroom,0,3);s.Tick(w,p,1.2f);
 bi=s.Tick(w,p,1.4f);Sent(s,bi);b[0]=Item(ObjectID.Mushroom,0,2);s.Tick(w,p,1.6f);
 bool emptyRestoring=s.Status==SkillStatus.Running&&AICraft.Requests.Count==2&&AICraft.Requests[1].from==12&&AICraft.Requests[1].to==0;
 Swap(w,m);s.Tick(w,p,1.7f);
 Check(emptyRestoring&&s.Status==SkillStatus.Done&&s.ConfirmedWork==3&&b[0].objectID==ObjectID.None&&b[12].objectID==ObjectID.Mushroom&&b[12].amount==2,
  "U multi-count empty hotbar: remaining stack restored to bag slot 12 ("+s.Reason+")");

 // DirectUseTick structured failure shapes: pairs differing only in slot/variation/count merge into 1 failure group
 {
  var buf=new FailureReportBuffer();
  // Pair 1: hotbar swap pushing hand gear (all-gear hotbar) + 8s no-decrease + restore confirmed with different slots, variations, and counts
  (w,p,b)=Setup();b[0]=Item(ObjectID.CopperSword,0,1);for(int i=1;i<10;i++)b[i]=Item(ObjectID.MiningPick,0,1);b[12]=Item(ObjectID.Mushroom,0,2);
  UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
  var s1=new InventorySkill(m);s1.Start(w,p,0);s1.Tick(w,p,0);Swap(w,m);s1.Tick(w,p,0.1f);bi=s1.Tick(w,p,0.6f);Sent(s1,bi);s1.Tick(w,p,8.7f);Swap(w,m);s1.Tick(w,p,8.8f);
  (w,p,b)=Setup();b[0]=Item(ObjectID.CopperSword,2,1);for(int i=1;i<10;i++)b[i]=Item(ObjectID.MiningPick,0,1);b[15]=Item(ObjectID.Mushroom,1,3);
  UseGoal(w,p,ObjectID.Mushroom,15);var m2=UseRow(w,p,out why);
  var s2=new InventorySkill(m2);s2.Start(w,p,0);s2.Tick(w,p,0);Swap(w,m2);s2.Tick(w,p,0.1f);bi=s2.Tick(w,p,0.6f);Sent(s2,bi);s2.Tick(w,p,8.7f);Swap(w,m2);s2.Tick(w,p,8.8f);
  var f1=s1.ResolveFailure();var f2=s2.ResolveFailure();
  buf.AddStructured(s1.Name,s1.ResolveWorkKey().NormalizedKey,f1.Shape,f1.Text,s1.ResolveTargets(),"",1f);
  buf.AddStructured(s2.Name,s2.ResolveWorkKey().NormalizedKey,f2.Shape,f2.Text,s2.ResolveTargets(),"",2f);
  var gs=buf.Take(out _,out _);
  const string wantNoDecShape="사용 입력 뒤 #초 동안 수량 감소를 관측하지 못함(Mushroom #→#) — 재사용 대기, 지금 쓸 수 없는 상태일 수 있음 · 핫바 교환 확인: Mushroom(변형 #, 개수 #) 가방 # → 핫바 #, 밀려난 CopperSword(변형 #, 개수 #) → 가방 # · 원래 핫바 복원 확인";
  Check(gs.Count==1&&gs[0].Count==2&&f1.Shape==wantNoDecShape&&f2.Shape==wantNoDecShape
   &&gs[0].Targets.Count==2&&gs[0].Targets[0]==s1.Key&&gs[0].Targets[1]==s2.Key&&s1.Key!=s2.Key,
   "U A07 no-decrease + swap note: pairs differing in slot/variation/count merge into 1 group (count=2) with raw targets ("+f1.Shape+")");

  // UseSwapUnseen shape normalizes 3s -> #초
  (w,p,b)=Setup();b[12]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
  var sUnseen=new InventorySkill(m);sUnseen.Start(w,p,0);sUnseen.Tick(w,p,0);sUnseen.Tick(w,p,3.1f);
  Check(sUnseen.ResolveFailure().Shape=="핫바 교환 요청 후 #초 초과, 양 슬롯 교환 미확인·사용 입력 없음",
   "U A07 UseSwapUnseen normalizes 3초 to #초 ("+sUnseen.ResolveFailure().Shape+")");

  // Target gone before input + swap note shape normalizes slot/item numbers
  (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
  var sGone=new InventorySkill(m);sGone.Start(w,p,0);sGone.Tick(w,p,0);b[3]=Item(ObjectID.Wood,2,7);sGone.Tick(w,p,0.2f);
  Check(sGone.ResolveFailure().Shape=="사용 입력 전에 핫바 #의 Mushroom이 사라지거나 바뀜(지금 Wood(변형 #, 개수 #)) — 사용 입력 없음",
   "U A07 target gone normalizes slot, variation, and count ("+sGone.ResolveFailure().Shape+")");

  // UseNotSent normalizes instrument window (0.4~0.6초 -> #~#초) and normal timeout (8초 -> #초)
  (w,p,b)=Setup();b[5]=Item(ObjectID.Guitar);UseGoal(w,p,ObjectID.Guitar);m=UseRow(w,p,out why);
  var sInst=new InventorySkill(m);sInst.Start(w,p,0);sInst.Tick(w,p,0);sInst.Tick(w,p,1.0f);
  (w,p,b)=Setup();b[3]=Item(ObjectID.Mushroom,0,2);UseGoal(w,p,ObjectID.Mushroom);m=UseRow(w,p,out why);
  var sNoSend=new InventorySkill(m);sNoSend.Start(w,p,0);sNoSend.Tick(w,p,0);sNoSend.Tick(w,p,8.5f);
  Check(sInst.ResolveFailure().Shape=="사용 입력을 보내지 못함 — Guitar의 연주 입력 시간(#~#초) 안에 실제 사용 입력이 나가지 않음"
   &&sNoSend.ResolveFailure().Shape=="사용 입력을 보내지 못함 — Mushroom의 #초 안에 실제 사용 입력이 나가지 않음",
   "U A07 UseNotSent normalizes 0.4~0.6초 and 8초 ("+sInst.ResolveFailure().Shape+" | "+sNoSend.ResolveFailure().Shape+")");
 }
}
}
