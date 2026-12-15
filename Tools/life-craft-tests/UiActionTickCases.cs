// The production UI action queues (AICraft.QueueInventoryChange with and without the posted tick, AICraft.QueueCraft) on the fake
// world: each posts at a tick no not yet applied entry holds, so two actions of one frame are never left at the same tick.
using Unity.Entities;
partial class Program {
 static void UiActionFreeTickChecks(){
  var(world,player,bag)=Setup();var em=world.EntityManager;
  em.Put(new Entity{Index=90},new Unity.NetCode.NetworkTime{ServerTick=new Unity.NetCode.NetworkTick{Value=100}});
  em.Put(player,new UIActionsCD{lastActionTick=new Unity.NetCode.NetworkTick{Value=99}});
  var queue=em.GetBuffer<UIActionBuffer>(player);
  bool plain=AICraft.QueueInventoryChange(world,player,default(Inventory.InventoryChangeData));
  bool observed=AICraft.QueueInventoryChange(world,player,default(Inventory.InventoryChangeData),out var posted,out _);
  bool craft=AICraft.QueueCraft(world,player,new Entity{Index=2,Version=7},ObjectID.Torch,1,out string how);
  Check(plain&&observed&&craft&&how=="UIActionBuffer"&&queue.Length==3&&queue[0].tick.Value==101&&queue[1].tick.Value==102&&posted.Value==102&&queue[2].tick.Value==103,
   $"three UI actions in one frame (an inventory change, an observed one, a craft) take three ticks ({queue[0].tick.Value}, {queue[1].tick.Value}, {queue[2].tick.Value}): none is left at a tick another holds");
  em.Put(player,new UIActionsCD{lastActionTick=new Unity.NetCode.NetworkTick{Value=103}});
  em.Put(new Entity{Index=90},new Unity.NetCode.NetworkTime{ServerTick=new Unity.NetCode.NetworkTick{Value=110}});
  AICraft.QueueInventoryChange(world,player,default(Inventory.InventoryChangeData));
  Check(queue.Length==4&&queue[3].tick.Value==111,"entries the server applied do not hold their ticks: the next action goes at the server's next tick");
 }
}
