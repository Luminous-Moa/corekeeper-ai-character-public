// The production recovery from the upgrade slot (MaintenanceSkill, AIMaintenance.Take / RecoveryDestination / RecoveryNoRoom, extracted into
// .generated/MaintenanceTake.cs) on a bag and a request state set here: a posted request not processed yet waits, a bag with no slot ends the skill.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace MaintTakeScene
{
    public sealed class MaintenanceRequest
    {
        public string Mode = "", Key = "", NormalizedKey = "";
        public LifeSelection Selection;
        public Entity Player, Station;
        public int SourceSlot = -1, InputSlot = -1, ExpectedLevel;
        public int2 Tile;
    }
    internal sealed class AIInventoryMove
    {
        internal const string ForgeTake = "maintenance_take";
        public string mode, key, normalizedKey, label;
        public Entity fromEntity, toEntity, chest;
        public int from, to, count;
        public ContainedObjectsBuffer beforeFrom, beforeTo;
        public AIGoal goal;
        public MaintenanceRequest maintenance;
    }
    internal sealed class InventorySkill : AISkill   // the posted move: the put is done at once, the take never seen done here
    {
        private readonly bool _put;
        public InventorySkill(AIInventoryMove move) { Key = move.key; _put = move.mode != AIInventoryMove.ForgeTake; }
        public override bool Start(World server, Entity player, float now) => true;
        public override BodyInput Tick(World server, Entity player, float now) { if (_put) Status = SkillStatus.Done; return BodyInput.Idle; }
    }
    internal static class AICraft { internal const float StationRange = 3f; }
    internal static class AIInventory   // a main bag of Slots.Length slots
    {
        internal static ContainedObjectsBuffer[] Slots;
        internal static bool IsMain(World world, Entity player, int slot) => slot >= 0 && slot < Slots.Length;
        internal static string SlotAllows(World world, Entity player, int slot, ContainedObjectsBuffer item) => null;
        internal static bool Read(World world, Entity player, int slot, out ContainedObjectsBuffer item)
        {
            bool main = IsMain(world, player, slot);
            item = main ? Slots[slot] : default;
            return main;
        }
        internal static int Destination(World world, Entity player, ContainedObjectsBuffer item, bool mainOnly, out int room)
        {
            int at = Array.FindIndex(Slots, x => x.objectID == ObjectID.None);
            room = at < 0 ? 0 : 1;
            return at;
        }
    }
    public abstract class MaintenanceStationSkill : AISkill   // already at the station
    {
        protected readonly MaintenanceRequest _request;
        protected string _phase;
        protected virtual bool NeedsStation => true;
        protected MaintenanceStationSkill(MaintenanceRequest request, string name, string arrivalPhase) { _request = request; Name = name; Key = request.Key; _phase = arrivalPhase; }
        public override bool Start(World world, Entity player, float now) => true;
        public override BodyInput Tick(World world, Entity player, float now) => WorkTick(world, player, now);
        protected abstract BodyInput WorkTick(World world, Entity player, float now);
    }
    public static partial class AIMaintenance
    {
        internal sealed class Pending
        {
            public MaintenanceRequest Request;
            public ContainedObjectsBuffer Current;
            public bool TakeConfirmed;
            public AIInventoryMove TakeMove;
        }
        internal sealed class PendingHandle
        {
            internal readonly Pending Value;
            internal PendingHandle(Pending p) { Value = p; }
        }
        internal static Pending Now;
        internal static string Waiting, Retained;   // Waiting: why the posted request is not seen processed (null: processed)
        internal static string LastFailShape => null;

        private static string QueueReady(World world, Entity player, Pending p, bool exactInput) => Waiting;
        internal static bool NoRoomForTest(World world, Entity player, out StepWhy kind, out string why, out List<string> items)
        {
            kind = StepWhy.None; why = ""; items = null;
            return RecoveryNoRoom(world, player, Now, ref kind, ref why, ref items);
        }

        internal static string StaleRequest(World world, Entity player, MaintenanceRequest request) => null;
        internal static PendingHandle Begin(World world, Entity player, MaintenanceRequest request) => new PendingHandle(Now);
        internal static string LiveTarget(World world, Entity player, MaintenanceRequest request, PendingHandle handle) => null;
        internal static void Retain(World world, Entity player, PendingHandle handle, string result, int runId = 0) { Retained = result; }
        internal static void CleanupIntent(World world, Entity player, PendingHandle handle, int runId = 0) { }

        // an upgrade: put and posted at once, its level change seen as soon as the request is processed
        internal static AIInventoryMove Put(World world, Entity player, MaintenanceRequest request, PendingHandle handle) => new AIInventoryMove { mode = "maintenance_put", key = request.Key + ":put" };
        internal static bool Post(World world, Entity player, MaintenanceRequest request, PendingHandle handle, out string why, out string whyShape) { why = whyShape = null; return true; }
        internal static bool Upgraded(World world, Entity player, PendingHandle handle) => Waiting == null;
        internal static string Processed(World world, Entity player, PendingHandle handle, bool input) => QueueReady(world, player, handle.Value, input);

        // the repair and the receipt are not reached by these scenes
        private static Exception Outside() => new InvalidOperationException("Outside the recovery scene");
        internal static bool ConfirmRepair(World world, Entity player, MaintenanceRequest request, PendingHandle handle, out MaintenanceResultFact outcome) => throw Outside();
        internal static void Complete(World world, Entity player, PendingHandle handle, MaintenanceResultFact outcome, int runId = 0) => throw Outside();
        internal static string Changes(World world, Entity player, PendingHandle handle) => throw Outside();
        internal static bool ReceivedIdentity(PendingHandle handle, out int observedLevel) => throw Outside();
        internal static MaintenanceResultFact UpgradeOutcome(World world, Entity player, PendingHandle handle, bool upgraded) => throw Outside();
    }

    public static class MaintenanceTakeTests
    {
        public static void Run(Action<bool, string> check)
        {
            var w = Harness.World;
            var p = Harness.Player;
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperMiningPick, "구리 곡괭이", 1, "llm:take#1", null, -1, 3, "recover");
            var request = new MaintenanceRequest { Mode = "recover", Key = "maintain:recover:1", NormalizedKey = "maintain:recover:#", SourceSlot = 3, InputSlot = 60, Player = p };
            var pending = AIMaintenance.Now = new AIMaintenance.Pending { Request = request, Current = new ContainedObjectsBuffer { objectID = ObjectID.CopperMiningPick, variation = 2, amount = 90 } };
            AIInventory.Slots = new ContainedObjectsBuffer[5];
            for (int i = 0; i < AIInventory.Slots.Length; i++) AIInventory.Slots[i] = new ContainedObjectsBuffer { objectID = ObjectID.Wood, amount = 1 };

            // An upgrade goes on to take its item back. The bag is full, but its posted request comes first: the skill waits and the check before the choice does not block.
            AIMaintenance.Waiting = "요청 처리 미확인; 회수 대기";
            var at = AIBody.Pos(w, p);
            var skill = new MaintenanceSkill(new MaintenanceRequest { Mode = "upgrade", Key = "maintain:upgrade:1", NormalizedKey = "maintain:upgrade:#", SourceSlot = 3, InputSlot = 60, Player = p, Tile = new int2((int)at.x, (int)at.z) });
            for (int i = 0; i < 3; i++) skill.Tick(w, p, i);
            bool waits = skill.Status == SkillStatus.Running && skill.ResultStage == AIMaintenance.Waiting && AIMaintenance.Retained == null && pending.TakeMove == null
                && !AIMaintenance.NoRoomForTest(w, p, out _, out _, out _);
            check(waits, $"the recovery of an upgrade waits while its request is unprocessed (status={skill.Status}, stage='{skill.ResultStage}')");

            // Processed: the same skill ends failed with the item named, the pending stays as it was.
            AIMaintenance.Waiting = null;
            skill.Tick(w, p, 3f);
            check(skill.Status == SkillStatus.Failed && skill.Reason.Contains("CopperMiningPick") && skill.Failure.Text == skill.Reason
                && AIMaintenance.Retained == skill.Reason && pending.TakeMove == null && !pending.TakeConfirmed,
                $"recovery with a full bag ends failed and keeps the pending (status={skill.Status}, why='{skill.Reason}')");

            bool blocked = AIMaintenance.NoRoomForTest(w, p, out var kind, out string why, out var items);
            pending.TakeConfirmed = true;
            bool receivedBlocked = AIMaintenance.NoRoomForTest(w, p, out _, out _, out _);
            pending.TakeConfirmed = false;
            check(blocked && kind == StepWhy.BagNoRoom && why == skill.Reason && items != null && items.Count == 1 && items[0] == "CopperMiningPick" && !receivedBlocked,
                $"the check before the choice blocks a full bag as bag_no_room, not an item already received (kind={kind}, received blocked={receivedBlocked})");

            // Slots freed: the next recovery asks for the move into the item's own slot, not the first empty one.
            AIInventory.Slots[1] = default; AIInventory.Slots[3] = default;
            var again = new MaintenanceSkill(request);
            again.Tick(w, p, 4f);
            check(!AIMaintenance.NoRoomForTest(w, p, out _, out _, out _) && again.Status == SkillStatus.Running && pending.TakeMove != null && pending.TakeMove.to == 3,
                $"recovery goes on once the bag has a slot (status={again.Status}, to={pending.TakeMove?.to})");
        }
    }
}
