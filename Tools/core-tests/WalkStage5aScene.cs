// Minimal stand-ins for running the real 6-area destination approach probes and smelt offscreen resolver
// extracted into namespace ApproachScene via SrcCut.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace ApproachScene
{
    public sealed class World { }
    public struct Entity
    {
        public int Index;
        public static readonly Entity Null = default;
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index;
        public static bool operator !=(Entity a, Entity b) => a.Index != b.Index;
        public override bool Equals(object o) => o is Entity e && e.Index == Index;
        public override int GetHashCode() => Index;
    }

    public enum ObjectID
    {
        None = 0,
        Wood,
        CopperOre,
        CopperBar,
        Torch,
        WoodenWorkBench,
        CopperWorkbench,
        Furnace,
        CookingPot,
        Mushroom,
        Root,
        CookedSoup,
        SalvageAndRepairStation,
        UpgradeForge,
    }

    public static class AIPlayerSpikeMod
    {
        public static void LogError(string msg, Exception e = null) { }
    }

    public sealed class AIObservation
    {
        public float3 pos;
        public static AIObservation Take(World w, Entity p, bool full) => new AIObservation { pos = AIBody.PosValue };
    }

    public sealed class AIGoal
    {
        public GoalKind kind;
        public ObjectID item = ObjectID.None;
        public int count;
        public string countIs = "total";
        public string where = "";
        public bool whereExplicit;
        public bool byCode;
        public string mode = "";
        public string second = "";
        public bool IsReal => kind != GoalKind.None;
    }

    public sealed class AICandidate
    {
        public string key = "";
        public string kind = "";
        public int2 tile;
        public bool digWall;
        public string targetLabel = "";
        public bool progress;
        public List<int2> digEdgeOk;
    }

    public sealed class TunnelPlan
    {
        public readonly List<int2> path = new List<int2>();
        public readonly List<int2> walls = new List<int2>();
        public bool partial, ShutLeg, noCloser, FrontAtEdge, nearFront;
        public AIWindowLeg.Gate front;
        public string frontWords = "";
        public float EstimatedSeconds = 3f;
        public string BlockSummary() => walls.Count + "개";
        public TunnelPlan(int steps = 5, int wallCount = 0)
        {
            for (int i = 0; i < steps; i++) path.Add(new int2(i, 0));
            for (int i = 0; i < wallCount; i++) walls.Add(new int2(i, 1));
        }
    }

    public static class AITestSwitches
    {
        public static bool ChestSortActive;
    }

    public static class AIBody
    {
        public static float3 PosValue;
        public static readonly Dictionary<ObjectID, int> Bag = new Dictionary<ObjectID, int>();
        public static float3 Pos(World w, Entity p) => PosValue;
        public static int2 TileOf(float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z));
        public static Dictionary<ObjectID, int> InventoryCounts(World w, Entity p) => new Dictionary<ObjectID, int>(Bag);
    }

    public static class AIEdge
    {
        public static int2 StandTile(World w, float3 p) => AIBody.TileOf(p);
    }

    public static class AIVision
    {
        public static Func<float3, float2, bool> CanSeeFn;
        public static bool CanSee(float3 pos, float2 tile)
            => CanSeeFn != null ? CanSeeFn(pos, tile) : math.distance(pos.xz, tile) <= 8f;
        public static bool CanSee(float3 pos, int2 tile) => CanSee(pos, (float2)tile);
    }

    public static class AIGoals
    {
        public static int GoalRevision = 1;
        public static int HaveTotal;
        public static long GotCount;
        public sealed class HaveSnap { public int Total; }
        public static void StepProgress(World w, Entity p, out HaveSnap have, out long got, out string s1, out string s2)
        {
            have = new HaveSnap { Total = HaveTotal };
            got = GotCount;
            s1 = "";
            s2 = "";
        }
    }

    public static class AILife
    {
        public static bool Satisfied;
        public static LifeSelection ForGoal(AIGoal g)
            => g == null ? null : new LifeSelection
            {
                Branch = g.kind.ToString().ToLowerInvariant(),
                Mode = g.mode ?? "",
                Item = g.item != ObjectID.None ? g.item.ToString() : "",
                Second = g.second ?? "",
                Where = g.where ?? "",
                RequestedCount = g.count,
                MatchesGoal = true,
                Goal = g,
            };
        public static bool RequestSatisfied(LifeSelection s) => Satisfied;
    }

    public static class AIMemory
    {
        public struct Station
        {
            public ObjectID id;
            public int2 tile;
            public long seenUnix;
        }
        public static readonly List<Station> Remembered = new List<Station>();
        public static List<Station> RememberedStations(float3 pos) => new List<Station>(Remembered);
    }

    public static class AIApproach
    {
        public static readonly Dictionary<int2, TunnelPlan> Routes = new Dictionary<int2, TunnelPlan>();
        public static readonly Dictionary<int2, TunnelPlan> WalkOnlyRoutes = new Dictionary<int2, TunnelPlan>();
        public static readonly Dictionary<int2, string> Why = new Dictionary<int2, string>();
        public static TunnelPlan FirstCached(World w, Entity p, IList<int2> stands, out int2 stand, out string why, bool walkOnly = false)
        {
            var map = walkOnly ? WalkOnlyRoutes : Routes;
            return AIApproachSearch.FirstOfThree<int2, TunnelPlan>(
                stands ?? Array.Empty<int2>(),
                (int2 tile, out string note) =>
                {
                    if (map.TryGetValue(tile, out var plan) && plan != null) { note = ""; return plan; }
                    note = Why.TryGetValue(tile, out var wmsg) ? wmsg : "길 없음";
                    return null;
                },
                out stand, out why,
                AIBrain.CanUseApproachPlan,
                AIBrain.ApproachRouteRejectWhy);
        }
        public static AICandidate WalkCandidate(int2 stand, string label, bool progress, WalkTargetKind walkTarget = WalkTargetKind.None)
            => new AICandidate { kind = "dig", key = $"dig:{stand.x},{stand.y}", tile = stand, targetLabel = label, progress = progress };
    }

    public static class AIBrain
    {
        public static AIGoal Goal = new AIGoal();
        public static readonly Dictionary<int2, TunnelPlan> Plans = new Dictionary<int2, TunnelPlan>();
        public static TunnelPlan PlanC(World w, Entity p, int2 tile, out string why, bool walkOnly = false)
        {
            if (Plans.TryGetValue(tile, out var plan) && plan != null)
            {
                why = "";
                return plan;
            }
            why = "길 없음";
            return null;
        }
        public static bool CanUseApproachPlan(TunnelPlan plan)
            => plan != null && AIDestApproachRules.CanUseApproachRoute(true, plan.partial, plan.ShutLeg, plan.noCloser, plan.FrontAtEdge, plan.nearFront);
        public static bool CanUseDirectMovePlan(TunnelPlan plan)
            => plan != null && AIDestApproachRules.CanUseDirectMoveRoute(true, plan.partial, plan.ShutLeg, plan.noCloser, plan.FrontAtEdge, plan.nearFront, plan.front.Unseen || plan.front.UnseenFound);
        public static string ApproachRouteRejectWhy(TunnelPlan plan, string fallbackWhy)
            => AIDestApproachRules.FormatRouteRejectWhy(plan != null, plan != null && plan.noCloser, plan != null && plan.ShutLeg, plan?.frontWords, fallbackWhy);
    }

    public static class AIChestStock
    {
        public sealed class NearSnap
        {
            public readonly List<string> Unseen = new List<string>();
            public readonly Dictionary<string, int> Counts = new Dictionary<string, int>(StringComparer.Ordinal);
            public int Count(string item) => Counts.TryGetValue(item, out int n) ? n : 0;
        }
        public static Func<int2, NearSnap> NearFn;
        public static NearSnap Near(int2 tile, string label, AIStockScope.NearKind kind)
            => NearFn != null ? NearFn(tile) : new NearSnap();
    }

    public static class AIBase
    {
        public sealed class ChestMem
        {
            public int2 tile;
            public long openedUnix;
            public bool fromTable;
            public bool tableFresh;
            public int free = 5;
            public readonly Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>();
        }
        public static readonly List<ChestMem> Known = new List<ChestMem>();
        public static readonly List<(int slot, ObjectID id, int amount)> StorableBag = new List<(int, ObjectID, int)>();
        public static List<ChestMem> KnownChests() => new List<ChestMem>(Known);
        public static List<(int slot, ObjectID id, int amount)> Storable(World w, Entity p, ObjectID filter)
            => StorableBag.FindAll(x => filter == ObjectID.None || x.id == filter);
        public static bool InPickedBase(string where, int2 tile) => true;
    }

    public static class AIShare
    {
        public static bool StoreRoledChestsMain(World w, Entity p, List<ObjectID> items, out List<(AIBase.ChestMem, ObjectID)> picks)
        {
            picks = new List<(AIBase.ChestMem, ObjectID)>();
            return false;
        }
        public static bool StoreRoledChests(World w, Entity p, List<ObjectID> items, out List<(AIBase.ChestMem, ObjectID)> picks)
        {
            picks = new List<(AIBase.ChestMem, ObjectID)>();
            return false;
        }
        public static bool PrepStoreOk(World w, int x, int y) => true;
    }

    public static class AIInventory
    {
        public static string NamedWhere;
        public static int2 NamedTile;
        public static readonly Dictionary<int2, int> ErrandSteps = new Dictionary<int2, int>();
        public static readonly Dictionary<int2, (Entity e, Dictionary<ObjectID, int> items)> Visible = new Dictionary<int2, (Entity, Dictionary<ObjectID, int>)>();
        public static int MovedCount;

        internal static string GoalChestWhere(string mode, out int2 tile)
        {
            tile = NamedTile;
            return NamedWhere;
        }
        internal static string ErrandRoute(World w, Entity p, AIBase.ChestMem m, out int steps, bool recordFound = true)
        {
            if (ErrandSteps.TryGetValue(m.tile, out steps)) return steps < 0 ? "길 없음" : "";
            steps = -1;
            return "길 없음";
        }
        internal static Entity MenuVisibleChest(World w, Entity p, AIBase.ChestMem m)
            => m != null && Visible.TryGetValue(m.tile, out var v) ? v.e : Entity.Null;
        internal static int ChestCount(World w, Entity chest, ObjectID id, int variation)
        {
            foreach (var v in Visible.Values)
                if (v.e == chest) return v.items.TryGetValue(id, out int n) ? n : 0;
            return 0;
        }
        internal static bool IsBaseWhere(string where) => string.Equals(where, "base", StringComparison.OrdinalIgnoreCase);
        internal static int MovedForGoal(AIGoal g) => MovedCount;
    }

    public static partial class AISmelt
    {
        public sealed class ViewInfo { public string OutputItem = ""; }
        public sealed class LoadInfo { public string Output = ""; }
        public sealed class Known
        {
            public string key = "";
            public ObjectID id = ObjectID.Furnace;
            public int2 tile;
            public object live;
            public ViewInfo view;
        }
        public sealed class RecipeInfo
        {
            public string Input = "CopperOre";
            public int PerOutput = 1;
        }

        public static readonly List<Known> Stations = new List<Known>();
        public static readonly Dictionary<(ObjectID station, ObjectID output), RecipeInfo> Recipes = new Dictionary<(ObjectID, ObjectID), RecipeInfo>();
        public static readonly Dictionary<string, LoadInfo> Loads = new Dictionary<string, LoadInfo>(StringComparer.Ordinal);
        public static int PutCount, GotCount;
        public static int BagInputCount, ChestInputCount;
        public static string UnseenNote = "";
        public static Func<Known, bool> TakeFitsFn;
        public static Func<Known, object> TakeOutputFn;

        private static void Progress(out int put, out int got) { put = PutCount; got = GotCount; }
        private static void StepProgressReadOnly(out int put, out int got) { put = PutCount; got = GotCount; }
        private static List<Known> KnownStations(World w, Entity p, bool record = true) => new List<Known>(Stations);
        public static Func<Known, bool> CanActVisibleFn;
        private static string ActiveStationKeyOrGoal(AIGoal g) => g?.where ?? "";
        private static bool CanActAtVisibleStation(World w, Entity p, Known k, AIGoal g, int put, int got) => CanActVisibleFn != null ? CanActVisibleFn(k) : true;
        private static bool HasPendingSentConfirmReadOnly(World w, Entity p, Known k) => false;
        private static RecipeInfo Recipe(World w, ObjectID station, ObjectID output)
            => Recipes.TryGetValue((station, output), out var r) ? r : null;
        private static ObjectID Id(string name) => Enum.TryParse(name, out ObjectID id) ? id : ObjectID.None;
        private static void Materials(World w, Entity p, Known k, ObjectID input, out int bag, out int chests, out string word, out string unseen)
        {
            bag = BagInputCount;
            chests = ChestInputCount;
            word = "기지 상자";
            unseen = UnseenNote;
        }
        private static bool PutOpen(World w, Known k, ObjectID output) => true;
        private static LoadInfo LoadAt(string key) => Loads.TryGetValue(key ?? "", out var l) ? l : null;
        private static bool TakeFits(World w, Known k, ObjectID output) => TakeFitsFn != null ? TakeFitsFn(k) : true;
        private static object TakeOutput(World w, Known k, ObjectID output, out string why)
        {
            why = "";
            return TakeOutputFn != null ? TakeOutputFn(k) : new object();
        }

        public static TunnelPlan TestResolveOffscreen(World w, Entity p, AIGoal g, List<Known> known, int put, ref Known k, out int2 st, out string why, out string shortWhy, out bool confirmedShort)
            => ResolveOffscreenStation(w, p, g, known, put, GotCount, ref k, out st, out why, out shortWhy, out confirmedShort);
    }

    public static partial class AICraft
    {
        public sealed class VisibleStation
        {
            public Entity entity;
            public ObjectID id;
            public float3 pos;
            public readonly List<ObjectID> recipes = new List<ObjectID>();
        }

        public static readonly List<ObjectID> Hand = new List<ObjectID>();
        public static readonly Dictionary<ObjectID, List<ObjectID>> PrefabRecipeMap = new Dictionary<ObjectID, List<ObjectID>>();
        public static readonly HashSet<ObjectID> ManualSet = new HashSet<ObjectID>();
        public static readonly List<VisibleStation> VisibleStations = new List<VisibleStation>();
        public static readonly Dictionary<ObjectID, List<(ObjectID id, int need, int have)>> MaterialsMap = new Dictionary<ObjectID, List<(ObjectID, int, int)>>();
        public static bool CanActVisible = true;
        public static string ShareDrawShortMsg;

        private static List<ObjectID> HandRecipes(World w, Entity p) => Hand;
        private static List<VisibleStation> StationsInView(World w, Entity p) => VisibleStations;
        private static string StationId(VisibleStation s)
        {
            var t = AIBody.TileOf(s.pos);
            return AIPlaces.ObjectId("station", s.id.ToString(), t.x, t.y);
        }
        private static bool Manual(World w, Entity e) => true;
        private static bool CanActAtVisibleStation(World w, Entity p, Entity e, ObjectID item, int requested) => CanActVisible;
        public static List<ObjectID> PrefabRecipes(World w, ObjectID id)
            => PrefabRecipeMap.TryGetValue(id, out var l) ? l : new List<ObjectID>();
        public static bool PrefabManual(World w, ObjectID id) => ManualSet.Contains(id);
        private static List<(ObjectID id, int need, int have)> Materials(World w, Entity p, ObjectID item, int calls)
            => MaterialsMap.TryGetValue(item, out var l) ? l : new List<(ObjectID, int, int)>();
        private static List<(ObjectID id, int need, int have)> RememberedUnitMaterials(World w, Entity p, ObjectID item, int2 stationTile, ObjectID stationId)
            => Materials(w, p, item, 1);
        private static string ShareDrawShortAt(int2 tile, List<(string item, int need, int bag, int chests)> counted) => ShareDrawShortMsg;
        public const float StationRange = 2.5f;
        public static Func<AIMemory.Station, List<int2>> StandTilesForFn;
        public static Func<AIMemory.Station, List<int2>> RootStandTilesForFn;
        public static List<int2> StandTilesFor(World w, Entity p, AIMemory.Station s)
            => StandTilesForFn != null ? StandTilesForFn(s) : new List<int2> { s.tile + new int2(1, 0) };
        internal static List<int2> DirectWalkStandsFor(World w, Entity p, ObjectID id, int2 tile, float reach)
            => StandTilesFor(w, p, new AIMemory.Station { id = id, tile = tile });
        public static List<int2> RootStandTilesFor(World w, Entity p, AIMemory.Station s)
            => RootStandTilesForFn != null ? RootStandTilesForFn(s) : new List<int2>();
        internal static List<AIMemory.Station> KnownMemoryAndBaseStations(float3 pos) => AIMemory.RememberedStations(pos);
        private static ObjectID StationFor(World w, Entity p, ObjectID item) => ObjectID.None;
    }

    public static class AIBasePlan
    {
        public sealed class BoundaryInfo { public readonly List<int2> Targets = new List<int2>(); }
        public static BoundaryInfo Boundary;
        public static BoundaryInfo WallBoundary(World w, Entity p) => Boundary;
    }

    public static class AIBasePlanPlace
    {
        public struct PlanSlotProbe
        {
            public bool Handled;
            public bool ConfirmedImpossible;
            public bool Waiting;
            public bool HasTarget;
            public bool CanActNow;
            public int RouteSteps;
            public int X, Y;
            public string TargetKey;
            public string RouteWhy;
            public bool WalkBack;
        }
        public static PlanSlotProbe NextProbe;
        public static PlanSlotProbe ProbePlanSlot(World w, Entity p, ObjectID item, int2 center, string planId, float arriveR, string stickyKey) => NextProbe;
        public static Func<ObjectID, int2, (bool ok, int2 root, int steps)> TryRootCutFn;
        internal static bool TryBasePlaceRootCut(World w, Entity p, ObjectID item, int2 anchor, out int2 rootTile, out int routeSteps)
        {
            if (TryRootCutFn != null)
            {
                var r = TryRootCutFn(item, anchor);
                rootTile = r.root; routeSteps = r.steps;
                return r.ok;
            }
            rootTile = default; routeSteps = -1;
            return false;
        }
    }

    public sealed class PlaceArea { public int2 center; public float radius; public string word; }
    public sealed class PlaceHold { public int x, y, left; }

    public static class AIPlaceSpot
    {
        public const int SearchR = 6;
        public static readonly List<AICandidate> Immediate = new List<AICandidate>();
        public static bool ForTileOk;
        public static bool ForTileNoStand;
        public static int2 ItemSize = new int2(1, 1);

        public static List<AICandidate> Candidates(World w, Entity p, ObjectID item, string label, string cur, bool check,
            out string w1, out string w2, bool b1, PlaceArea area, bool areaOnly, PlaceHold hold, bool plan, List<int2> boundary = null)
        {
            w1 = ""; w2 = "";
            return new List<AICandidate>(Immediate);
        }
        public static bool ForTile(World w, Entity p, ObjectID item, int2 tile, bool b, object o1, object o2, out object spot, out string note, out bool noStand)
        {
            spot = null; note = ""; noStand = ForTileNoStand;
            return ForTileOk;
        }
        public static int2 SizeOf(ObjectID item) => ItemSize;
    }

    public sealed class AITileReader
    {
        public static Func<int2, bool> WalkableFn;
        public AITileReader(World w) { }
        public bool Walkable(int2 p) => WalkableFn != null ? WalkableFn(p) : true;
    }

    public static class AIFarm
    {
        public static bool IsWater(AITileReader tr, int2 p) => false;
    }

    public static class AIObjects
    {
        public static List<int2> OccupiedInView(World w, Entity p) => new List<int2>();
        public static List<int2> BlockedInView(World w, Entity p, out int n) { n = 0; return new List<int2>(); }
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
            public readonly List<(ObjectID item, float t, int2 at)> Placed = new List<(ObjectID, float, int2)>();
            public int ShapeCursor;
            public float Start;
            public string FullWhy = "", FullKey = "";
            public int FullFilled;
            public readonly AreaMem Area = new AreaMem();
            public PlaceNoChoiceFact LastWhy = PlaceNoChoiceFact.Empty;
            public bool LastWhyNoWay;
            public string RouteFact = "";
            public FacilityPile Contents;
            public bool WalkToDirect;
        }

        private const string RouteKey = "route";
        public static State S = new State();
        public static PlaceTarget CurrentTarget;
        public static bool BoundaryFlag;
        public static bool PlanPlaceFlag;
        public static bool InAreaFlag;
        public static string NoChoiceWhy = "";

        private static PlaceTarget Target(World w, Entity p, out string err, bool readOnly = false) { err = ""; return CurrentTarget; }
        private static bool BoundaryGoal(AIGoal g, PlaceTarget t) => BoundaryFlag;
        private static void SideStands(AITileReader tr, float3 me, int2 tile, List<int2> stands) => stands.Add(tile + new int2(1, 0));
        public static string VisibleRefusalMsg;
        private static string ExactTileVisibleRefusal(World w, Entity p, float3 me, ObjectID item, int2 center) => VisibleRefusalMsg;
        private static List<int2> Remaining(World w, Entity p, ObjectID item, List<int2> shape, bool recordSkip = true) => new List<int2>(shape);
        private static bool IsSkipped(State s, int2 p) => false;
        private static bool PlanPlace(PlaceTarget t) => PlanPlaceFlag;
        private static bool InArea(World w, Entity p, PlaceTarget t) => InAreaFlag;
        private static bool CountsIn(PlaceTarget t, ObjectID item, int2 at) => true;
        private static Dictionary<int2, string> RememberedObjects() => new Dictionary<int2, string>();
        private static bool WouldChestSkipReadOnly(World w, Entity p, AIGoal g, PlaceTarget t) => false;
        private static DestApproachProbe ProbeDrop(World w, Entity p, AIGoal g, string stickyTargetKey, PlaceTarget t, DestApproachProbe probe) => probe;
        private static void LogChanged(string key, string msg) { }
        private static List<(int2 t, int2 w)> DigEdge(TunnelPlan p) => new List<(int2, int2)>();
        private static string EdgeText(TunnelPlan p, List<(int2 t, int2 w)> edge) => "";
        private static string DoorsOn(TunnelPlan p) => null;
        public static void TestGo(World w, Entity p, string curKey, PlaceTarget t, string purpose, List<AICandidate> res, int maxTries = 3, string failFact = null)
            => Go(w, p, curKey, t, purpose, res, maxTries, failFact);
    }

    public static partial class AIMaintenance
    {
        public sealed class PendingStub { public bool Upgraded; }
        public sealed class RepairGoalStub { public bool IsCompleted; public int GoalRev; public string PinnedWhere = ""; }
        public sealed class SalvageReqStub { public string Where = ""; }
        public sealed class SalvageStub { public bool PutConfirmed; public string PostedKind = ""; public SalvageReqStub Request = new SalvageReqStub(); }
        public sealed class State
        {
            public PendingStub Pending;
            public RepairGoalStub RepairGoal;
            public GoalSalvageState SalvageGoal;
            public SalvageStub Salvage;
        }

        public static readonly List<(string where, ObjectID id, int2 tile, Entity visibleEntity, bool inView, long seenUnix)> KnownList
            = new List<(string, ObjectID, int2, Entity, bool, long)>();
        public static State CurrentState = new State();
        public static bool PreCheckOk = true;
        public static int MutationCount;

        internal static bool PreCheckGoalAction(
            World world, Entity player, AIGoal g,
            out StepWhy blockKind, out string blockWhy, out List<string> relatedItems,
            out bool postedWaiting, out bool upgradePendingHold, out string upgradePendingItem,
            out bool allSkippedFull, out bool readFailed, out int readFailCount,
            out bool unconfirmedLimit, bool countReadFailure = true)
        {
            if (countReadFailure) MutationCount++;
            blockKind = StepWhy.None; blockWhy = ""; relatedItems = null;
            postedWaiting = false; upgradePendingHold = false; upgradePendingItem = "";
            allSkippedFull = false; readFailed = false; readFailCount = 0; unconfirmedLimit = false;
            return PreCheckOk;
        }
        private static State Sync(World w, Entity p) => CurrentState;
        private static bool SameOriginalGoal(PendingStub p) => false;
        private static object SalvageGoal() => null;
        private static object EndedFor(State s, object g) => null;
        private static List<(string where, ObjectID id, int2 tile, Entity visibleEntity, bool inView, long seenUnix)> KnownStationsFor(World w, Entity p, string mode)
            => new List<(string, ObjectID, int2, Entity, bool, long)>(KnownList);
        private static ObjectID Facility(string mode) => mode == "upgrade" ? ObjectID.UpgradeForge : ObjectID.SalvageAndRepairStation;
        public static void TestBuildStationOptions(World w, Entity p, float3 pos,
            List<(string where, ObjectID id, int2 tile, Entity visibleEntity, bool inView, long seenUnix)> known,
            Func<string, bool> isExhausted,
            List<MaintStationOption> options,
            List<(int2 stand, TunnelPlan route, string routeWhy)> routes)
            => BuildStationOptions(w, p, pos, known, isExhausted, null, options, routes);
    }

    public static partial class AICook
    {
        public sealed class PotView { public int2 tile; public ObjectID id = ObjectID.CookingPot; }
        public sealed class PotMem
        {
            public int2 tile;
            public ObjectID id = ObjectID.CookingPot;
            public string avoid = "";
            public bool cooking;
        }
        public static readonly List<PotView> InViewPots = new List<PotView>();
        public static readonly List<PotMem> KnownPotList = new List<PotMem>();
        public static bool HasPutPair = true;
        public static bool HasFillIng = true;
        public static object BestPairObj = new object();
        public static bool IsHungry;
        public static bool ActionableVisible = true;
        public static bool VisibleNeedsWalk;
        public static int MemoryRankVal = 1;

        private static bool HasBagPutPair(World w, Entity p, string a, string b) => HasPutPair;
        private static bool HasBagFillIngredient(World w, Entity p, string a) => HasFillIng;
        private static object BestPair(World w, Entity p) => BestPairObj;
        private static bool NeedsFood(World w, Entity p, AIObservation o) => IsHungry;
        private static List<PotView> KnownPotsInView(World w, Entity p, string where) => new List<PotView>(InViewPots);
        private static bool HasActionableVisiblePot(World w, Entity p, AIObservation o, LifeSelection g, PotView pot, object best, bool hungry, out bool requiresWalk)
        {
            requiresWalk = VisibleNeedsWalk;
            return ActionableVisible;
        }
        private static string PotKey(PotView pot) => AIPlaces.ObjectId("pot", pot.id.ToString(), pot.tile.x, pot.tile.y);
        private static string PotKey(PotMem pot) => AIPlaces.ObjectId("pot", pot.id.ToString(), pot.tile.x, pot.tile.y);
        private static List<PotMem> KnownPots() => new List<PotMem>(KnownPotList);
        private static bool KnowsAnyPot() => KnownPotList.Count > 0;
        private static bool InBase(PotMem m) => true;
        private static bool CountlessPutSatisfied(LifeSelection s) => false;
        private static int MemoryRank(World w, Entity p, PotMem m, string mode, bool better, string item, string second) => MemoryRankVal;
        private static bool IsOffscreenPotEligible(World w, Entity p, PotMem m, string where, string mode, bool better, string item, string second)
        {
            if (m == null) return false;
            if (!(where == "" ? InBase(m) : PotKey(m) == where)) return false;
            if (where != "" && mode == "") return true;
            return (m.avoid == "" || mode == "put" && !m.cooking) && MemoryRank(w, p, m, mode, better, item, second) >= 0;
        }
    }

    public static class SceneReset
    {
        public static void All()
        {
            AITestSwitches.ChestSortActive = false;
            AIBody.PosValue = float3.zero;
            AIBody.Bag.Clear();
            AIVision.CanSeeFn = null;
            AIGoals.GoalRevision = 1;
            AIGoals.HaveTotal = 0;
            AIGoals.GotCount = 0;
            AILife.Satisfied = false;
            AIMemory.Remembered.Clear();
            AIApproach.Routes.Clear();
            AIApproach.WalkOnlyRoutes.Clear();
            AIApproach.Why.Clear();
            AIBrain.Goal = new AIGoal();
            AIBrain.Plans.Clear();
            AIChestStock.NearFn = null;
            AIBase.Known.Clear();
            AIBase.StorableBag.Clear();
            AIInventory.NamedWhere = null;
            AIInventory.NamedTile = default;
            AIInventory.ErrandSteps.Clear();
            AIInventory.Visible.Clear();
            AIInventory.MovedCount = 0;
            AISmelt.Stations.Clear();
            AISmelt.Recipes.Clear();
            AISmelt.Loads.Clear();
            AISmelt.PutCount = 0;
            AISmelt.GotCount = 0;
            AISmelt.BagInputCount = 0;
            AISmelt.ChestInputCount = 0;
            AISmelt.UnseenNote = "";
            AISmelt.TakeFitsFn = null;
            AISmelt.TakeOutputFn = null;
            AISmelt.CanActVisibleFn = null;
            AICraft.Hand.Clear();
            AICraft.PrefabRecipeMap.Clear();
            AICraft.ManualSet.Clear();
            AICraft.VisibleStations.Clear();
            AICraft.MaterialsMap.Clear();
            AICraft.CanActVisible = true;
            AICraft.ShareDrawShortMsg = null;
            AICraft.StandTilesForFn = null;
            AICraft.RootStandTilesForFn = null;
            AIMaintenance.KnownList.Clear();
            AIMaintenance.CurrentState = new AIMaintenance.State();
            AIMaintenance.PreCheckOk = true;
            AIMaintenance.MutationCount = 0;
            AIBasePlan.Boundary = null;
            AIBasePlanPlace.NextProbe = default;
            AIBasePlanPlace.TryRootCutFn = null;
            AIPlaceSpot.Immediate.Clear();
            AIPlaceSpot.ForTileOk = false;
            AIPlaceSpot.ForTileNoStand = false;
            AIPlaceSpot.ItemSize = new int2(1, 1);
            AITileReader.WalkableFn = null;
            AIPlaceGoal.S = new AIPlaceGoal.State();
            AIPlaceGoal.CurrentTarget = null;
            AIPlaceGoal.BoundaryFlag = false;
            AIPlaceGoal.PlanPlaceFlag = false;
            AIPlaceGoal.InAreaFlag = false;
            AIPlaceGoal.NoChoiceWhy = "";
            AIPlaceGoal.VisibleRefusalMsg = null;
            AICook.InViewPots.Clear();
            AICook.KnownPotList.Clear();
            AICook.HasPutPair = true;
            AICook.HasFillIng = true;
            AICook.BestPairObj = new object();
            AICook.IsHungry = false;
            AICook.ActionableVisible = true;
            AICook.VisibleNeedsWalk = false;
            AICook.MemoryRankVal = 1;
        }
    }
}
