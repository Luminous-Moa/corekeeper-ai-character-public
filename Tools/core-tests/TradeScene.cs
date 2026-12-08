// Game values for the two complete production trade types compiled by SrcCut.
using System.Collections.Generic;
using TradeScene.Unity.Entities;
using TradeScene.Unity.NetCode;
using TradeScene.Inventory;

namespace TradeScene.Unity.Entities
{
    public struct Entity
    {
        public int Index;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index;
        public static bool operator !=(Entity a, Entity b) => a.Index != b.Index;
        public override bool Equals(object o) => o is Entity e && e.Index == Index;
        public override int GetHashCode() => Index;
    }
    public class World { public readonly Dictionary<(int, int), ContainedObjectsBuffer> Slots = new Dictionary<(int, int), ContainedObjectsBuffer>(); }
}
namespace TradeScene.Unity.NetCode { public struct NetworkTick { public int Value; } }
namespace TradeScene.Unity.Mathematics { public struct int2 { } }
namespace TradeScene.Inventory
{
    public struct InventoryChangeData { public int Slot; }
    public struct CraftActionData { public int Slot; }
}
namespace TradeScene
{
    public enum ObjectID { None, Tool, Wood }
    public struct Item { public ObjectID objectID; public int variation, amount; }
    public struct ContainedObjectsBuffer
    {
        public Item objectData;
        public int auxDataIndex, variationUpdateCount;
        public ObjectID objectID => objectData.objectID;
        public int amount => objectData.amount;
        public int variation => objectData.variation;
        public bool EqualsExact(ContainedObjectsBuffer other) => Equals(other);
    }
    public class AIGoal { }
    public class MaintenanceRequest { public Entity Player; public int InputSlot, SourceSlot; public ContainedObjectsBuffer BeforeItem; }
    public static partial class AIMaintenance
    {
        internal static readonly List<(int slot, ContainedObjectsBuffer item, GearSlotChangeKind kind)> NotedMoves = new List<(int, ContainedObjectsBuffer, GearSlotChangeKind)>();
        internal static void NoteGearMove(int slot, ContainedObjectsBuffer item, GearSlotChangeKind kind, int otherSlot = -1) => NotedMoves.Add((slot, item, kind));
    }
    static class AIGoals { public static int GoalRevision; }
    class ObjectInfo { public bool isStackable; }
    static class AIInventory
    {
        internal static bool Read(World w, Entity e, int slot, out ContainedObjectsBuffer value) => w.Slots.TryGetValue((e.Index, slot), out value);
        internal static ObjectInfo Info(ContainedObjectsBuffer b) => b.objectID == ObjectID.None ? null : new ObjectInfo { isStackable = b.objectID == ObjectID.Wood };
        internal static bool Identity(ContainedObjectsBuffer a, ContainedObjectsBuffer b) => a.objectID == b.objectID && a.variation == b.variation && a.auxDataIndex == b.auxDataIndex;
        internal static InventoryStamp Stamp(ContainedObjectsBuffer b) => new InventoryStamp((int)b.objectID, b.variation, b.auxDataIndex, b.amount, b.variationUpdateCount, Info(b)?.isStackable == true);
        internal static int Quantity(ContainedObjectsBuffer b) => Stamp(b).Count;
    }
    static class TradeChecks
    {
        internal static void Moves()
        {
            foreach (string mode in new[] { "move", "store", "take", "maintenance_put", "maintenance_take", "salvage_put", "salvage_take", "equip", "unequip", "hold", "use", "give", "drop", "inspect", null })
            foreach (bool swap in new[] { false, true })
            {
                var m = new AIInventoryMove { mode = mode, swap = swap };
                bool chest = mode == "store" || mode == "take", bag = !swap && (chest || mode == "move");
                bool forge = mode == "maintenance_put" || mode == "maintenance_take";
                Program.Check(m.IsChestTransfer == chest && m.IsBagAmountMove == bag && m.IsForgeTransfer == forge && m.IsAmountMove == (bag || forge)
                    && m.ReceivesInBag == (mode == "take" || mode == "maintenance_take") && m.IsFloorMove == (mode == "drop" || mode == "give")
                    && m.UsesSingleSlotQuantity == (swap || mode == "equip" || mode == "unequip" || mode == "hold" || mode == "use"), $"inventory: routing {mode ?? "(none)"}, swap={swap}");
            }
            var w = new World(); var item = new ContainedObjectsBuffer { objectData = new Item { objectID = ObjectID.Tool, variation = 4, amount = 18 }, auxDataIndex = 3, variationUpdateCount = 9 };
            var m1 = new AIInventoryMove { from = 1, to = 4, beforeFrom = item, beforeTo = new ContainedObjectsBuffer { variationUpdateCount = 2 } };
            var pending = new AIMaintenance.Pending { Current = item };
            w.Slots[(0, 1)] = default;
            var got = item; got.variationUpdateCount = 2; w.Slots[(0, 4)] = got;
            AIMaintenance.NotedMoves.Clear();
            Program.Check(m1.ObservedAmount(w) == 1 && m1.MatchesEquipmentReceipt(got) && pending.ConfirmForgeTake(w, m1)
                && pending.TakeConfirmed && pending.ReceivedItem.EqualsExact(got), "inventory: both readers accept the actual destination stamp; the source stamp can differ");
            Program.Check(AIMaintenance.NotedMoves.Count == 1
                && AIMaintenance.NotedMoves[0].slot == 4
                && AIMaintenance.NotedMoves[0].item.EqualsExact(got)
                && AIMaintenance.NotedMoves[0].kind == GearSlotChangeKind.TakenFromStation,
                "inventory: ConfirmForgeTake records TakenFromStation on destination slot 4 with received item");

            // ConfirmForgePut and ConfirmSalvagePut record MovedToStation on SourceSlot
            AIMaintenance.NotedMoves.Clear();
            var putReq = new MaintenanceRequest { Player = new Entity { Index = 0 }, SourceSlot = 2, InputSlot = 9, BeforeItem = item };
            w.Slots[(0, 9)] = item;
            var forgePutPending = new AIMaintenance.Pending { Request = putReq };
            forgePutPending.ConfirmForgePut(w);
            var salvagePutPending = new AIMaintenance.Pending { Request = putReq };
            salvagePutPending.ConfirmSalvagePut(item);
            Program.Check(AIMaintenance.NotedMoves.Count == 2
                && AIMaintenance.NotedMoves[0].slot == 2 && AIMaintenance.NotedMoves[0].item.EqualsExact(item) && AIMaintenance.NotedMoves[0].kind == GearSlotChangeKind.MovedToStation
                && AIMaintenance.NotedMoves[1].slot == 2 && AIMaintenance.NotedMoves[1].item.EqualsExact(item) && AIMaintenance.NotedMoves[1].kind == GearSlotChangeKind.MovedToStation,
                "inventory: ConfirmForgePut and ConfirmSalvagePut record MovedToStation on SourceSlot with BeforeItem");
            got.objectData.amount--; w.Slots[(0, 4)] = got;
            Program.Check(m1.ObservedAmount(w) == 0 && m1.ObservedAmount(w, pendingMaintenance: true) == 1 && !m1.MatchesEquipmentReceipt(got),
                "inventory: a worn destination counts as an identity in maintenance observation but fails the exact equipment receipt");
            w.Slots.Remove((0, 4));
            Program.Check(m1.ObservedAmount(w) == 0 && m1.ObservedAmount(w, pendingMaintenance: true) == 0, "inventory: no receipt without both slots");
        }
        internal static void Posts()
        {
            var record = new AIMaintenance.Pending();
            Program.Check(!record.Posted && record.PostedKind == "" && record.PostedRev == -1, "maintenance: an unposted intent has no post revision or kind");
            foreach (string kind in new[] { "put", "craft", "take", "salvage" })
            {
                int rev = ++AIGoals.GoalRevision; var tick = new NetworkTick { Value = rev + 20 };
                if (kind == "craft") record.RecordPost(tick, new CraftActionData { Slot = rev });
                else record.RecordPost(tick, new InventoryChangeData { Slot = rev }, kind);
                Program.Check(record.Posted && record.PostedRev == rev && record.PostedTick.Value == tick.Value && record.PostedKind == kind
                    && (kind == "craft" ? record.Craft.Slot : record.Change.Slot) == rev, $"maintenance: {kind} records its accepted payload, tick and goal");
            }
            int prior = record.PostedRev; var previous = record.PostedTick; int slot = record.Change.Slot;
            AIGoals.GoalRevision++; record.RetainSalvageInput();
            Program.Check(record.Posted && record.PostedKind == "put" && record.PostedRev == prior && record.PostedTick.Value == previous.Value
                && record.Change.Slot == slot && record.Observation.Contains("되찾기 가능"), "maintenance: an unconsumed salvage restores the return path with the original posting evidence");
        }
    }
}
