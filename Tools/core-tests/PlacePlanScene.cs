using System;
using System.Collections.Generic;
using global::Unity.Mathematics;

// Minimal ECS/world stand-ins for SrcCut's PlacePlanScene (real AIPlaces.cs shape/exact-tile/plan assembly + real AIBasePlanPlace Options & ProbePlanSlot).
namespace PlacePlanScene
{
    public struct World { }
    public struct Entity : IEquatable<Entity>
    {
        public int Index;
        public static readonly Entity Null = new Entity { Index = 0 };
        public bool Equals(Entity o) => Index == o.Index;
        public override bool Equals(object o) => o is Entity e && Equals(e);
        public override int GetHashCode() => Index;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index;
        public static bool operator !=(Entity a, Entity b) => a.Index != b.Index;
    }

    public enum ObjectID { None, Torch, Wood, Chest, CopperWorkbench, Furnace, CookingPot }
    public enum TileType { none, ground, wall, floor }
    public enum SkillStatus { Running, Done, Failed }

    public sealed class ObjectInfo { public TileType tileType = TileType.none; }
    public struct TileCD { public TileType tileType; }

    public static class PugDatabase
    {
        public static readonly Dictionary<ObjectID, ObjectInfo> Infos = new Dictionary<ObjectID, ObjectInfo>();
        public static ObjectInfo GetObjectInfo(ObjectID id, int variation = 0)
            => Infos.TryGetValue(id, out var info) ? info : new ObjectInfo();
    }

    public static class Time
    {
        public static float realtimeSinceStartup = 100f;
    }

    public sealed class AIAgent
    {
        public string Name = "Alice";
        public static AIAgent Cur = new AIAgent();
    }

    public static class AIPlayerSpikeMod
    {
        public static string WorldId = "w1";
        public static readonly List<string> Logs = new List<string>();
        public static void Log(string msg) => Logs.Add(msg);
        public static void LogError(string msg, Exception e = null) => Logs.Add("ERR: " + msg);
    }

    public static class EventRecord
    {
        public static string StorageChestPlace(ChestSkipNote fact, string source) => $"{source}:{(fact != null ? "fact" : "none")}";
    }

    public static class AIPlanner
    {
        public static readonly List<string> Events = new List<string>();
        public static int HostEventNotes;
        public static bool NextPutsBackNow;
        public static bool NextPutsBack(AIGoal g) => NextPutsBackNow;
        public static void SayFor(AIAgent a, string msg) { }
        public static void AddEventRecord(string rec, bool force = false) => Events.Add(rec);
        public static void NoteChestHostEvent() => HostEventNotes++;
    }

    public static class AITestSwitches
    {
        public static bool ChestSortActive;
    }

    public sealed class AIObservation { public float3 pos; }

    public sealed class AIGoal
    {
        public GoalKind kind;
        public ObjectID item;
        public int count;
        public string where = "";
        public string source = "llm:Alice#1";
        public bool whereExplicit;
        public bool byCode;
        public bool IsReal => kind != GoalKind.None;
    }

    public static class AIGoals
    {
        public static int GoalRevision = 1;
        public static int ChecksAsked;
        public static void CheckSoon() => ChecksAsked++;
    }

    // the drops as the ledger's game side reads them: Lying are still there; ChestBack: what is said of the chests at the end
    public static class AIFacilityBook
    {
        public static readonly HashSet<FacilityDrop> Lying = new HashSet<FacilityDrop>();
        public static bool SpareInBase;   // a chest of the base holds the item
        public static int SyncSpillCalls;
        public static bool InBaseChest(ObjectID item, int2 at) => SpareInBase;
        public static ObjectID IdOf(string item) => Enum.TryParse(item, out ObjectID id) ? id : ObjectID.None;
        public static bool Alive(World w, FacilityDrop d, out float3 at) { at = new float3(d.X, 0f, d.Y); return Lying.Contains(d); }
        public static bool CanCarryDrop(World w, Entity p, FacilityDrop d, out float3 at) => Alive(w, d, out at) && AIBody.BagHasRoomFor(w, p, IdOf(d.Item));
        public static List<FacilityDrop> LiveContentsDrops(World w, List<FacilityEvent> chests) => new List<FacilityDrop>(Lying);
        public static void SyncSpillsAfterContents(World w, List<FacilityEvent> chests) => SyncSpillCalls++;
        public static string ChestBack(World w, List<FacilityEvent> chests) => $" · {chests.Count} chest(s), {Lying.Count} left";
    }

    public sealed class TunnelPlan
    {
        public readonly List<int2> path = new List<int2>();
        public readonly List<(int2 p, ObjectID obj, int hits)> walls = new List<(int2, ObjectID, int)>();
        public readonly Dictionary<int2, (PathBreak kind, Entity e)> breaks = new Dictionary<int2, (PathBreak, Entity)>();
        public readonly List<(int2 p, FillKind kind)> fills = new List<(int2, FillKind)>();
        public bool partial, ShutLeg, noCloser, FrontAtEdge, nearFront;
        public string frontWords = "";
        public float EstimatedSeconds = 3f;
        public TunnelPlan(int steps, int wallCount = 0)
        {
            for (int i = 0; i < steps; i++) path.Add(new int2(i, 0));
            for (int i = 0; i < wallCount; i++) walls.Add((new int2(i, 1), ObjectID.None, 1));
        }
    }

    public static class AIBrain
    {
        public static AIGoal Goal = new AIGoal();
        public static bool AutoBagTidyRunning;
        public static bool AutoBagTidyPendingNow;
        public static bool AutoBagTidyRunningNow() => AutoBagTidyRunning;
        public static bool AutoBagTidyPending(World w, Entity p) => AutoBagTidyPendingNow;
        public static readonly Dictionary<int2, TunnelPlan> Plans = new Dictionary<int2, TunnelPlan>();
        public static readonly Dictionary<int2, TunnelPlan> WalkOnlyPlans = new Dictionary<int2, TunnelPlan>();
        public static TunnelPlan PlanC(World w, Entity p, int2 tile, out string why, bool walkOnly = false)
        {
            why = "길 없음";
            if (walkOnly && WalkOnlyPlans.TryGetValue(tile, out var wp)) { why = ""; return wp; }
            if (!walkOnly && Plans.TryGetValue(tile, out var pl)) { why = ""; return pl; }
            return null;
        }
        public static bool CanUseApproachPlan(TunnelPlan plan)
            => plan != null && AIDestApproachRules.CanUseApproachRoute(true, plan.partial, plan.ShutLeg, plan.noCloser, plan.FrontAtEdge, plan.nearFront);
        public static string ApproachRouteRejectWhy(TunnelPlan plan, string fallbackWhy)
            => AIDestApproachRules.FormatRouteRejectWhy(plan != null, plan != null && plan.noCloser, plan != null && plan.ShutLeg, plan?.frontWords, fallbackWhy);
    }

    public class AISkill { public SkillStatus Status; }
    public sealed class PlaceTilesSkill : AISkill { }
    public sealed class PlaceSkill : AISkill { }

    public static class AIBody
    {
        public static float3 PosValue;
        public static readonly Dictionary<ObjectID, int> Bag = new Dictionary<ObjectID, int>();
        public static AISkill Current;
        public static float3 Pos(World w, Entity p) => PosValue;
        public static int2 TileOf(float3 p) => new int2((int)Math.Round(p.x), (int)Math.Round(p.z));
        public static Dictionary<ObjectID, int> InventoryCounts(World w, Entity p) => new Dictionary<ObjectID, int>(Bag);
        public static readonly HashSet<ObjectID> NoRoomFor = new HashSet<ObjectID>();
        public static bool BagHasRoomFor(World w, Entity p, ObjectID id) => !NoRoomFor.Contains(id);
    }

    public static class AIVision
    {
        public static Func<float3, float2, bool> CanSeeFn;
        public static bool CanSee(float3 me, float2 pt) => CanSeeFn != null ? CanSeeFn(me, pt) : math.distance(me.xz, pt) <= 16f;
        public static bool CanSee(float3 me, int2 pt) => CanSee(me, (float2)pt);
    }

    public static class AIEdge
    {
        public static readonly Dictionary<int2, Entity> PlacedEntities = new Dictionary<int2, Entity>();
        public static readonly HashSet<int2> ProtectedRoots = new HashSet<int2>();
        public static int2 StandTile(World w, float3 p) => AIBody.TileOf(p);
        public static Entity PlacedAt(World w, int2 p, out ObjectID id)
        {
            id = ObjectID.None;
            return PlacedEntities.TryGetValue(p, out var e) ? e : Entity.Null;
        }
        public static bool IsProtectedRoot(int2 p) => ProtectedRoots.Contains(p);
        public static string ShapeEdgeNote(List<int2> order) => "";
    }

    public static class RootSkill
    {
        public static readonly HashSet<int2> Roots = new HashSet<int2>();
        public static bool IsRoot(AITileReader tr, int2 p) => Roots.Contains(p);
    }

    public static class AIFarmRoots
    {
        public static string NoHandReason;
        public static string NoHand(World w, Entity p) => NoHandReason;
    }

    public sealed class AITileReader
    {
        public static readonly HashSet<int2> Walls = new HashSet<int2>();
        public static readonly HashSet<int2> Unwalkable = new HashSet<int2>();
        public static readonly Dictionary<int2, List<TileCD>> TileLayers = new Dictionary<int2, List<TileCD>>();
        public AITileReader(World w) { }
        public bool HasWall(int2 p, out TileCD t, out bool ore, out int oreTs)
        {
            ore = false; oreTs = 0;
            if (Walls.Contains(p)) { t = new TileCD { tileType = TileType.wall }; return true; }
            t = new TileCD { tileType = TileType.ground }; return false;
        }
        public bool Walkable(int2 p) => !Walls.Contains(p) && !Unwalkable.Contains(p);
        public TileCD Top(int2 p) => new TileCD { tileType = Walls.Contains(p) ? TileType.wall : TileType.ground };
        public List<TileCD> Layers(int2 p) => TileLayers.TryGetValue(p, out var l) ? l : new List<TileCD>();
    }

    public static class AIFarm
    {
        public struct Crop { }
        public static readonly HashSet<int2> Waters = new HashSet<int2>();
        public static readonly Dictionary<int2, Crop> VisibleCrops = new Dictionary<int2, Crop>();
        public static bool IsWater(AITileReader tr, int2 p) => Waters.Contains(p);
        public static Dictionary<int2, Crop> CropsInView(World w, float3 me) => VisibleCrops;
    }

    public static class AIObjects
    {
        public static readonly HashSet<int2> Occupied = new HashSet<int2>();
        public static HashSet<int2> OccupiedInView(World w, Entity p) => new HashSet<int2>(Occupied);
        public static HashSet<int2> BlockedInView(World w, Entity p, out int n) { n = 0; return new HashSet<int2>(); }
    }

    public sealed class AICandidate
    {
        public string kind = "";
        public string key = "";
        public ObjectID itemId;
        public int2 tile;
        public List<int2> tiles;
        public bool placeAt;
        public bool placePlanSlot;
        public bool progress;
        public int2 placeStand;
        public bool digWalkOnly;
        public string targetLabel = "";
        public float waitSeconds, digArrive;
    }

    public static class AIApproach
    {
        public static AICandidate WalkCandidate(int2 stand, string label, bool progress, WalkTargetKind walkTarget = WalkTargetKind.None)
            => new AICandidate { kind = "dig", key = $"dig:{stand.x},{stand.y}", tile = stand, targetLabel = label, progress = progress };
    }

    public static class AIMemory
    {
        public sealed class Station { public ObjectID id; public int2 tile; }
    }

    public static class AICraft
    {
        public static Func<AIMemory.Station, List<int2>> StandTilesForFn;
        public static Func<AIMemory.Station, List<int2>> RootStandTilesForFn;
        public static List<int2> StandTilesFor(World w, Entity p, AIMemory.Station s) => StandTilesForFn != null ? StandTilesForFn(s) : new List<int2> { s.tile + new int2(1, 0) };
        public static List<int2> RootStandTilesFor(World w, Entity p, AIMemory.Station s) => RootStandTilesForFn != null ? RootStandTilesForFn(s) : new List<int2>();
    }

    public static class AIFirstRepair
    {
        public static IList<(int x, int y)> NearSlots(ObjectID item, List<BasePlanSlot> slots) => null;
    }

    public sealed class PlaceArea { public int2 center; public float radius; public string word; }
    public sealed class PlaceHold { public int x, y, left; }

    public static class AIPlaceSpot
    {
        public sealed class Spot { public int2 stand; }
        public const int SearchR = 6;
        public static int2 ItemSize = new int2(1, 1);
        public static readonly HashSet<(ObjectID item, int2 tile)> EntitiesOn = new HashSet<(ObjectID, int2)>();
        public static readonly HashSet<int2> ForTileOkTiles = new HashSet<int2>();
        public static Func<int2, bool> ForTileNoStandFn;
        public static Func<ObjectID, bool> IsTilemapItemFn;
        public static string LastBlockedNote = "";

        public static int2 SizeOf(ObjectID item) => ItemSize;
        public static bool IsTilemapItem(World w, ObjectID item)
        {
            if (IsTilemapItemFn != null) return IsTilemapItemFn(item);
            var info = PugDatabase.GetObjectInfo(item, 0);
            return info != null && info.tileType != TileType.none;
        }
        public static string NoPlaceText(AITileReader tr, int2 f) => null;
        public static bool IsLava(AITileReader tr, int2 f) => false;
        public static bool CanGoOnWater(ObjectID item) => false;
        public static bool CanGoOnLand(ObjectID item) => true;
        public static Entity EntityOn(World w, ObjectID item, int2 p, int2 sz, object extra)
            => EntitiesOn.Contains((item, p)) ? new Entity { Index = 100 } : Entity.Null;
        public static void NoteBlocked(Entity p, string note) => LastBlockedNote = note ?? "";
        public static bool ForTile(World w, Entity p, ObjectID item, int2 tile, bool b, object o1, object o2, out Spot spot, out string note, out bool noStand)
        {
            noStand = ForTileNoStandFn != null && ForTileNoStandFn(tile);
            if (ForTileOkTiles.Contains(tile))
            {
                spot = new Spot { stand = tile + new int2(1, 0) };
                note = "";
                return true;
            }
            spot = null;
            note = "놓기 불가";
            return false;
        }
        public static AICandidate ExactTileCandidate(World w, Entity p, ObjectID item, int2 tile, string head, string why, bool progress, out string none, out bool noStand)
        {
            noStand = ForTileNoStandFn != null && ForTileNoStandFn(tile);
            if (ForTileOkTiles.Contains(tile))
            {
                none = null;
                return new AICandidate { kind = "place", key = $"place:{item}@{tile.x},{tile.y}", itemId = item, tile = tile, placeAt = true, progress = progress };
            }
            none = "놓기 불가";
            return null;
        }
        public static List<AICandidate> Candidates(World w, Entity p, ObjectID item, string head, string why, bool progress,
            out string none, out int outside, bool b1, PlaceArea area, bool areaOnly, PlaceHold hold, bool plan, List<int2> boundary = null)
        {
            none = ""; outside = 0;
            return new List<AICandidate>();
        }
    }

    public static class AIBasePlan
    {
        public sealed class BoundaryStatus
        {
            public readonly List<int2> Targets = new List<int2>();
            public bool Complete;
            public bool HasPlan;
            public string Describe() => "";
        }
        public static bool On;
        public static List<BasePlanSlot> Slots;
        public static bool Pending;
        public static int Judge = 1;
        public static readonly HashSet<string> DiggingAccessIds = new HashSet<string>(StringComparer.Ordinal);
        public static BoundaryStatus Boundary;
        public static BoundaryStatus WallBoundary(World w, Entity p) => Boundary;
        public static int Carried(string member, string item) => 0;
        public static bool MovingNow(string item, string member) => false;
        public static List<BasePlanSlot> PlanSlots(out bool pending, out int judge) { pending = Pending; judge = Judge; return Slots; }
        public static void SlotChanged(string why, bool freed = false) { }
        public static string PlaceUse(World w, Entity p, ObjectID item) => null;
        public static HashSet<(int x, int y)> DigTodo() => null;
        public static bool DiggingAccess(BasePlanSlot s) => s != null && DiggingAccessIds.Contains(s.Id);
        public static (int dug, int all, int progress) SlotDigProgress(List<BasePlanSlot> blocked, HashSet<BasePlanSlot> accessBlocked) => (0, 1, 0);
        public static string FirstWaitKey() => "k1";
        public static bool PlaceStops(string key, string item, out string why) { why = ""; return false; }
        public static PlanNoSlotState NoSlotState = PlanNoSlotState.Requested;
        public static int NoSlotWaitMin;
        public static PlanNoSlotState NoSlotStatus(out int waitMin) { waitMin = NoSlotWaitMin; return NoSlotState; }
        public static void NoteSlot(string key, bool missing, bool digging) { }
    }

    public static partial class AIBasePlanPlace
    {
        public const string WalkLabel = "기지 설계 계획 자리";
        public static bool LastWalkBack { get; private set; }
        static readonly PlanSlotHolds _holds = new PlanSlotHolds();
        static string _world = "";
        static readonly Dictionary<string, (string key, long since)> _wait = new Dictionary<string, (string, long)>(StringComparer.Ordinal);
        static readonly Dictionary<string, (int rev, float at, string wait, string stop)> _note = new Dictionary<string, (int, float, string, string)>(StringComparer.Ordinal);
        static readonly Dictionary<string, int> _refused = new Dictionary<string, int>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> _logged = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, (string key, float at, bool digging)> _waitKey = new Dictionary<string, (string, float, bool)>(StringComparer.Ordinal);
        static readonly PlanDefers _defers = new PlanDefers();
        static readonly Dictionary<string, long> _firstSince = new Dictionary<string, long>(StringComparer.Ordinal);
        static readonly HashSet<string> _firstSaid = new HashSet<string>(StringComparer.Ordinal);
        static long NowMs => (long)(Time.realtimeSinceStartup * 1000.0);
        static string Me => AIAgent.Cur?.Name ?? "";
        public static bool BaseItemResult = true;
        public static bool InMainResult = true;
        public static Func<World, int2, bool> HasBaseItemAtFn;
        public static Func<ObjectID, IList<BasePlanSlot>, IList<(int x, int y)>> NearSlotsForFn;

        public static bool BaseItem(World w, ObjectID id) => BaseItemResult && id != ObjectID.None;
        static bool HasBaseItemAt(World w, int2 t)
            => HasBaseItemAtFn != null ? HasBaseItemAtFn(w, t) : AIEdge.PlacedAt(w, t, out ObjectID atId) != Entity.Null && (atId == ObjectID.None || BaseItem(w, atId));
        static IList<(int x, int y)> NearSlotsFor(World w, ObjectID item, IList<BasePlanSlot> slots)
            => NearSlotsForFn != null ? NearSlotsForFn(item, slots) : AIFirstRepair.NearSlots(item, slots as List<BasePlanSlot>);
        static void Fresh()
        {
            string w = AIPlayerSpikeMod.WorldId ?? "";
            if (w == _world) return;
            _world = w; _holds.Clear(); _wait.Clear(); _note.Clear(); _refused.Clear(); _logged.Clear(); _waitKey.Clear(); _defers.Clear(); _firstSince.Clear(); _firstSaid.Clear();
        }
        static void DesignSeen(List<BasePlanSlot> slots, long now) { }
        static bool InMain(int2 p) => InMainResult;
        static void EnteredBase(string member) { }
        static void Clear(string member) { _wait.Remove(member); _waitKey.Remove(member); }
        static void LogOnce(string k, string sig, string msg) { }
        static long Waited(string member, string key, long now) => 0;
        static void Seen(World w, Entity p, float3 me, BasePlanSlot s, ObjectID item) { }
        static void BusyStopped(List<BasePlanSlot> slots, ObjectID item, int2 size, string member, long now, long waitSince, string onlyId, HashSet<(int x, int y)> dig) { }
        static List<AICandidate> Deferred(World server, Entity player, ObjectID item, PlanPlaceAnswer a, int2 size, string head, bool toBlocks, List<BasePlanSlot> slots, long now, string tried, List<string> busySlots, out string none)
        {
            none = $"{head}: {a.Why}{tried}";
            return new List<AICandidate>();
        }
        public static void Release(string why) { }
        public static void ResetInternal()
        {
            _world = "";
            _holds.Clear(); _wait.Clear(); _note.Clear(); _refused.Clear(); _logged.Clear(); _waitKey.Clear(); _defers.Clear(); _firstSince.Clear(); _firstSaid.Clear();
            LastWalkBack = false;
            BaseItemResult = true;
            InMainResult = true;
            HasBaseItemAtFn = null;
            NearSlotsForFn = null;
        }
    }

    public static class AIShare
    {
        public static Func<AIGoal, int, int, ChestPlaceDecision> ChestPlaceCheckFn;
        public static Func<ChestPlaceDecision, bool> CanRenewPlacingFn;
        public static int MutatingCheckCalls;
        public static int ReadOnlyCheckCalls;
        public static int RenewCalls;
        public static int TakenCalls;

        public static ChestPlaceDecision ChestPlaceCheck(World w, AIGoal g, int x, int y, bool readOnly = false)
        {
            if (readOnly) ReadOnlyCheckCalls++;
            else MutatingCheckCalls++;
            return ChestPlaceCheckFn != null ? ChestPlaceCheckFn(g, x, y) : new ChestPlaceDecision();
        }
        public static bool ChestPlacingRenew(ChestPlaceDecision d)
        {
            RenewCalls++;
            return CanRenewPlacingFn == null || CanRenewPlacingFn(d);
        }
        public static bool CanRenewChestPlacingReadOnly(ChestPlaceDecision d)
            => CanRenewPlacingFn == null || CanRenewPlacingFn(d);
        public static void ChestTaken(ChestPlaceDecision d) => TakenCalls++;
    }

    public static partial class AIPlaceGoal
    {
        public sealed class PlaceTarget
        {
            public PlaceRef Ref = new PlaceRef();
            public string Label = "자리";
            public int2 Center;
            public float ArriveR;
            public float AreaR;
            public bool ExactTile;
            public List<int2> Shape;
            public object Plots;
            public readonly List<int2> Stands = new List<int2>();
        }
        public sealed class AreaMem { public bool Holds((int x, int y) p, out string s) { s = ""; return false; } }
        public sealed class State
        {
            public PlaceRef Ref;
            public int ShapeCursor;
            public readonly List<(ObjectID item, float t, int2 at)> Placed = new List<(ObjectID, float, int2)>();
            public readonly List<(int2 at, string why)> Skipped = new List<(int2, string)>();
            public PlaceNoChoiceFact LastWhy = PlaceNoChoiceFact.Empty;
            public float Start;
            public string FullWhy = "", FullKey = "";
            public int FullFilled;
            public readonly AreaMem Area = new AreaMem();
            public PlaceRef RangeRef;
            public string RangeWhy = "";
            public readonly List<int2> RangeStands = new List<int2>();
            public readonly ChestPlaceHold ChestHold = new ChestPlaceHold();
            public float ChestAskAt = -100f;
            public FacilityPile Contents; public string ChestBack = "";
            public (string plan, FacilityPile pile) Later;
            public (FacilityDrop drop, FacilityGone line) Went;
        }

        public static State S = new State();
        private static string RouteKey = "route";
        public static PlaceTarget CurrentTarget;
        public static bool BoundaryFlag;
        public static bool PlanPlaceFlag;
        public static bool InAreaFlag;
        public static string NoChoiceWhy => S.LastWhy == null || S.LastWhy.IsEmpty ? "" : S.LastWhy.Detail;

        private static PlaceTarget Target(World w, Entity p, out string err)
        {
            err = null;
            if (CurrentTarget == null) return null;
            if (CurrentTarget.Ref != null && CurrentTarget.Ref.IsShape)
                CurrentTarget.Shape = ShapeList(CurrentTarget.Ref);
            return CurrentTarget;
        }

        private static bool Arrived(World w, Entity p, PlaceTarget t, out float d) { d = 0f; return false; }
        private static bool PickupDone(World w, Entity p, out string text) { text = ""; return false; }
        private static void PickupCandidates(World w, Entity p, AIObservation o, string curKey, List<AICandidate> res) { }
        public static GoalTargetVerdict EvaluateGotoTarget(World w, Entity p) => GoalTargetVerdict.Valid();
        public static readonly List<(FacilityDrop drop, FacilityGone line)> Drops = new List<(FacilityDrop, FacilityGone)>();   // the drops round the lines the place is for
        private static List<(FacilityDrop drop, FacilityGone line)> DropsOf(World w, ObjectID item, PlaceTarget t) => Drops;
        private static int DropCount(World w, ObjectID item, PlaceTarget t) => DropsLying;
        public static int DropsLying;   // what the place may pick up from the ground
        private const int DropWaitSeconds = 1, DropTries = 3;
        private static float PickupReach(World w, Entity p) => 1.4f;
        private static bool ObjectOnTile(World w, Entity p, int2 t) => false;
        private static bool InRange(PlaceTarget t) => false;
        private static void LogChanged(string key, string msg) { }
        private static string ShareSkip(World w, Entity p, AIGoal g, PlaceTarget t) => null;
        private static bool BoundaryGoal(AIGoal g, PlaceTarget t) => BoundaryFlag;
        private static bool CountsIn(PlaceTarget t, ObjectID item, int2 at) => true;
        private static void SideStands(AITileReader tr, float3 me, int2 tile, List<int2> stands) => stands.Add(tile + new int2(1, 0));
        private static bool PlanPlace(PlaceTarget t) => PlanPlaceFlag;
        private static bool InArea(World w, Entity p, PlaceTarget t) => InAreaFlag;
        private static Dictionary<int2, string> RememberedObjects() => new Dictionary<int2, string>();
        private static List<int2> Chain(List<int2> left, int2 first) => new List<int2>(left);
        private static List<AICandidate> BoundaryCandidates(World w, Entity p, string curKey, AIGoal g, AIBasePlan.BoundaryStatus b, List<AICandidate> res) => res;

        private static void Go(World w, Entity p, string curKey, PlaceTarget t, string why, List<AICandidate> res)
        {
            var stands = t.Stands.Count > 0 ? t.Stands : new List<int2> { t.Center + new int2(1, 0) };
            for (int i = 0; i < stands.Count; i++)
            {
                var plan = AIBrain.PlanC(w, p, stands[i], out _);
                if (AIBrain.CanUseApproachPlan(plan))
                {
                    res.Add(AIApproach.WalkCandidate(stands[i], t.Label, true));
                    return;
                }
            }
        }

        private static bool AreaGo(World w, Entity p, string curKey, PlaceTarget t, string why, List<AICandidate> res, bool towardCentre = false)
            => AreaGo(w, p, curKey, t, why, res, towardCentre, out _, out _, false);

        private static bool AreaGo(World w, Entity p, string curKey, PlaceTarget t, string why, List<AICandidate> res, bool towardCentre, out int filled, out string kinds, bool range = false)
        {
            filled = 0; kinds = "";
            return false;
        }

        public static List<AICandidate> RunCandidatesNow(World w, Entity p, AIObservation o, string curKey = "")
            => CandidatesNow(w, p, o, curKey);
        public static bool RunHolds(World w, AITileReader tr, ObjectID item, int2 p)
            => Holds(w, tr, item, p);
        public static void RunNoteChestBack(ObjectID item, FacilityEvent chest, List<FacilityDrop> drops) => NoteChestBack(item, chest, drops);
        public static void RunTakeLater(AIGoal g) => TakeLater(g);
        public static void RunEndContents(World w, string why) => EndContents(w, why);
        public static bool RunChestsLeft(World w, Entity p, AIGoal g, PlaceTarget t) => ChestsLeft(w, p, g, t);
    }

    public static class SceneReset
    {
        public static void All()
        {
            PugDatabase.Infos.Clear();
            Time.realtimeSinceStartup = 100f;
            AIAgent.Cur = new AIAgent { Name = "Alice" };
            AIPlayerSpikeMod.WorldId = "w1";
            AIPlayerSpikeMod.Logs.Clear();
            AIPlanner.Events.Clear();
            AIPlanner.HostEventNotes = 0;
            AIPlanner.NextPutsBackNow = AIFacilityBook.SpareInBase = false;
            AIFacilityBook.SyncSpillCalls = 0;
            AITestSwitches.ChestSortActive = false;
            AIBrain.Goal = new AIGoal();
            AIBrain.AutoBagTidyRunning = false;
            AIBrain.AutoBagTidyPendingNow = false;
            AIBrain.Plans.Clear();
            AIBrain.WalkOnlyPlans.Clear();
            AIBody.PosValue = float3.zero;
            AIBody.Bag.Clear();
            AIBody.NoRoomFor.Clear();
            AIFacilityBook.Lying.Clear();
            AIGoals.ChecksAsked = 0;
            AIBody.Current = null;
            AIVision.CanSeeFn = null;
            AIEdge.PlacedEntities.Clear();
            AIEdge.ProtectedRoots.Clear();
            RootSkill.Roots.Clear();
            AIFarmRoots.NoHandReason = null;
            AICraft.StandTilesForFn = null;
            AICraft.RootStandTilesForFn = null;
            AITileReader.Walls.Clear();
            AITileReader.Unwalkable.Clear();
            AITileReader.TileLayers.Clear();
            AIFarm.Waters.Clear();
            AIFarm.VisibleCrops.Clear();
            AIObjects.Occupied.Clear();
            AIPlaceSpot.ItemSize = new int2(1, 1);
            AIPlaceSpot.EntitiesOn.Clear();
            AIPlaceSpot.ForTileOkTiles.Clear();
            AIPlaceSpot.ForTileNoStandFn = null;
            AIPlaceSpot.IsTilemapItemFn = null;
            AIPlaceSpot.LastBlockedNote = "";
            AIBasePlan.On = false;
            AIBasePlan.Slots = null;
            AIBasePlan.Pending = false;
            AIBasePlan.Judge = 1;
            AIBasePlan.DiggingAccessIds.Clear();
            AIBasePlan.Boundary = null;
            AIBasePlan.NoSlotState = PlanNoSlotState.Requested;
            AIBasePlan.NoSlotWaitMin = 0;
            AIBasePlanPlace.ResetInternal();
            AIShare.ChestPlaceCheckFn = null;
            AIShare.CanRenewPlacingFn = null;
            AIShare.MutatingCheckCalls = 0;
            AIShare.ReadOnlyCheckCalls = 0;
            AIShare.RenewCalls = 0;
            AIShare.TakenCalls = 0;
            AIPlaceGoal.S = new AIPlaceGoal.State();
            AIPlaceGoal.CurrentTarget = null;
            AIPlaceGoal.BoundaryFlag = false;
            AIPlaceGoal.PlanPlaceFlag = false;
            AIPlaceGoal.InAreaFlag = false;
            AIPlaceGoal.DropsLying = 0;
            AIPlaceGoal.Drops.Clear();
        }
    }
}
