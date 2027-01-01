// Minimal Unity/ECS and game-boundary stubs so production AISmelt.Facts, AICook.Facts,
// and AIReportWorld.Facts compile and execute offline against the real Unity-free Core.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

namespace Unity.Entities
{
    public struct Entity : IEquatable<Entity>
    {
        public int Index, Version;
        public static Entity Null => default;
        public bool Equals(Entity o) => Index == o.Index && Version == o.Version;
        public override bool Equals(object o) => o is Entity e && Equals(e);
        public override int GetHashCode() => HashCode.Combine(Index, Version);
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
    }

    public sealed class DynamicBuffer<T>
    {
        readonly List<T> _items = new List<T>();
        public int Length => _items.Count;
        public T this[int i] { get => _items[i]; set => _items[i] = value; }
        public void Add(T item) => _items.Add(item);
    }

    public sealed class EntityManager
    {
        readonly HashSet<Entity> _entities = new HashSet<Entity>();
        readonly HashSet<(Entity, Type)> _has = new HashSet<(Entity, Type)>();
        readonly Dictionary<(Entity, Type), object> _data = new Dictionary<(Entity, Type), object>();
        readonly Dictionary<(Entity, Type), object> _buffers = new Dictionary<(Entity, Type), object>();
        int _next = 1;
        public Entity New() { var e = new Entity { Index = _next++, Version = 1 }; _entities.Add(e); return e; }
        public bool Exists(Entity e) => _entities.Contains(e);
        public void AddComponent<T>(Entity e) => _has.Add((e, typeof(T)));
        public void SetComponentData<T>(Entity e, T v) where T : struct { _has.Add((e, typeof(T))); _data[(e, typeof(T))] = v; }
        public T GetComponentData<T>(Entity e) where T : struct => _data.TryGetValue((e, typeof(T)), out var v) ? (T)v : default;
        public void RemoveComponent<T>(Entity e) { _has.Remove((e, typeof(T))); _data.Remove((e, typeof(T))); }
        public bool HasComponent<T>(Entity e) => _has.Contains((e, typeof(T)));
        public void PutBuffer<T>(Entity e, DynamicBuffer<T> buf) => _buffers[(e, typeof(T))] = buf;
        public void RemoveBuffer<T>(Entity e) => _buffers.Remove((e, typeof(T)));
        public bool HasBuffer<T>(Entity e) => _buffers.ContainsKey((e, typeof(T)));
        public DynamicBuffer<T> GetBuffer<T>(Entity e, bool readOnly = false) => (DynamicBuffer<T>)_buffers[(e, typeof(T))];
    }

    public sealed class World
    {
        public bool IsCreated = true;
        public EntityManager EntityManager = new EntityManager();
    }
}

public enum ObjectID
{
    None = 0,
    Wood = 1,
    Stone = 2,
    Furnace = 10,
    SmelterKiln = 11,
    WoodenWorkBench = 12,
    SalvageAndRepairStation = 13,
    Torch = 14,
    CookingPot = 15,
    CopperOre = 20,
    CopperBar = 21,
    TinOre = 22,
    TinBar = 23,
    Glass = 24,
    HeartBerry = 30,
    Mushroom = 31,
    GlowTulip = 32,
    HeartBerryPlant = 33,
    HeartBerrySeed = 34,
    RootSeed = 35,
    WoodHoe = 40,
    WaterCan = 41,
    CopperMiningPick = 50,
    WoodSword = 51,
    CopperHelm = 52,
    ScrapPart = 53,
    BossLarva = 3003,
    LarvaHiveBoss = 3005,
    SlimeBoss = 3020,
}

public enum ObjectType { NonUsable, MiningPick, MeleeWeapon, Helm, BreastArmor, PantsArmor }
public sealed class ObjectInfo { public bool isStackable; public ObjectType objectType; }
public struct ObjectDataCD { public ObjectID objectID; public int amount, variation; }
public struct DurabilityCD { public int maxDurability; }
public struct FullnessCD { public int maxFullness; }
public struct EquippedObjectCD { public int equippedSlotIndex; }
public struct HungerCD { public int hunger; }
public struct ContainedObjectsBuffer
{
    public ObjectDataCD objectData;
    public ObjectID objectID { get => objectData.objectID; set => objectData.objectID = value; }
    public int amount { get => objectData.amount; set => objectData.amount = value; }
    public int variation { get => objectData.variation; set => objectData.variation = value; }
}

public static class PugDatabase
{
    public static Dictionary<ObjectID, ObjectInfo> InfoMap = new Dictionary<ObjectID, ObjectInfo>();
    public static Dictionary<ObjectID, int> DurabilityMap = new Dictionary<ObjectID, int>();
    public static void Reset() { InfoMap.Clear(); DurabilityMap.Clear(); }
    public static ObjectInfo GetObjectInfo(ObjectID id, int variation = 0) => InfoMap.TryGetValue(id, out var info) ? info : null;
    public static bool TryGetComponent<T>(ObjectDataCD obj, out T value) where T : struct
    {
        if (typeof(T) == typeof(DurabilityCD) && DurabilityMap.TryGetValue(obj.objectID, out int max))
        {
            value = (T)(object)new DurabilityCD { maxDurability = max };
            return true;
        }
        value = default;
        return false;
    }
}

public static class AIPlayerSpikeMod
{
    public static readonly List<string> Errors = new List<string>();
    public static void Log(string s) { }
    public static void LogError(string s, Exception e) => Errors.Add($"{s}: {e?.Message}");
}

public static partial class AISmelt
{
    public sealed class Live { public Entity entity; public bool readOk = true; }
    public sealed class Known
    {
        public string key = "";
        public ObjectID id;
        public int2 tile;
        public Live live;
        public SmeltView view;
        public bool inBase;
        public BoardStation baseState;
        public bool freshRead;
    }

    public sealed class State
    {
        public Dictionary<string, SmeltLoad> loads = new Dictionary<string, SmeltLoad>(StringComparer.Ordinal);
    }

    public static State S = new State();
    public static long Now = 1000;
    public static Func<World, ObjectID, IEnumerable<ObjectID>> OnStationRecipes;
    public static Func<World, ObjectID, ObjectID, SmeltRecipe> OnRecipe;
    public static Func<World, ObjectID, ObjectID, SmeltUnsupported> OnUnsupported;
    public static Func<World, Entity, int, int, int> OnSlotRoom;
    public static Func<World, ObjectID, SmeltView, SmeltRecipe> OnInputRecipe;
    public static int SlotRoomCalls;
    public static Func<Known, ObjectID, (int bag, int chests, List<StockChest> unseen)> OnMaterials;

    public static void Reset()
    {
        S = new State();
        Now = 1000;
        SlotRoomCalls = 0;
        OnStationRecipes = null;
        OnRecipe = null;
        OnUnsupported = null;
        OnSlotRoom = null;
        OnInputRecipe = null;
        OnMaterials = null;
    }

    static IEnumerable<ObjectID> StationRecipes(World server, ObjectID id) =>
        OnStationRecipes != null ? OnStationRecipes(server, id) : Array.Empty<ObjectID>();

    static SmeltRecipe Recipe(World server, ObjectID id, ObjectID item) =>
        OnRecipe != null ? OnRecipe(server, id, item) : null;

    static SmeltUnsupported Unsupported(World server, ObjectID id, ObjectID item) =>
        OnUnsupported != null ? OnUnsupported(server, id, item) : null;

    static ObjectID Id(string name) => Enum.TryParse(name, out ObjectID id) ? id : ObjectID.None;
    static int Unit(ObjectID mat) => 1;

    static int SlotRoom(World server, Entity entity, int slot, int unit)
    {
        SlotRoomCalls++;
        return OnSlotRoom != null ? OnSlotRoom(server, entity, slot, unit) : 0;
    }

    static void MaterialsSeen(World server, Entity player, Known k, ObjectID mat, out int bag, out int chests, out List<StockChest> unseen)
    {
        if (OnMaterials != null)
        {
            var r = OnMaterials(k, mat);
            bag = r.bag; chests = r.chests; unseen = r.unseen;
            return;
        }
        bag = 0; chests = 0; unseen = new List<StockChest>();
    }

    static SmeltLoad LoadAt(string key) => S.loads.TryGetValue(key, out var l) ? l : null;

    static SmeltRecipe InputRecipe(World server, ObjectID id, SmeltView view) =>
        OnInputRecipe != null ? OnInputRecipe(server, id, view) : null;
}

public static partial class AICook
{
    public const int MaxPairs = 5;

    public sealed class Pair
    {
        public int n;
        public bool better;
        public int cookedHunger, rawA, rawB;
        public string label = "";
        public string why = "";
        public string Text => $"{label} x{n}";
    }

    public sealed class PotView
    {
        public int2 tile;
        public int outN;
        public bool Empty;
        public PotLook Look;
        public PotUse use = new PotUse { Kind = PotUseKind.Use };
        public bool outputMine;
    }

    public sealed class PotMem
    {
        public ObjectID id = ObjectID.CookingPot;
        public int2 tile;
        public long seenUnix;
        public PotLook lastLook;
        public PotUse avoidUse;
        public int outN;
        public bool busy;
    }

    public sealed class State
    {
        public Dictionary<string, PotMem> pots = new Dictionary<string, PotMem>(StringComparer.Ordinal);
    }

    public static State S = new State();
    public static HashSet<ObjectID> Ingredients = new HashSet<ObjectID>();
    public static Func<ObjectID, ObjectID, Pair> OnPredict;
    public static List<PotView> InViewPotsList = new List<PotView>();

    public static void Reset()
    {
        S = new State();
        Ingredients = new HashSet<ObjectID>();
        OnPredict = null;
        InViewPotsList = new List<PotView>();
    }

    static bool IsIngredient(World server, ObjectID id) => Ingredients.Contains(id);
    static Pair Predict(World server, ObjectID a, ObjectID b) => OnPredict != null ? OnPredict(a, b) : null;
    static List<PotView> KnownPotsInView(World server, Entity player) => new List<PotView>(InViewPotsList);
    static PotUse UseOf(PotView v) => v.use;
    static bool OutputMine(PotView v) => v.outputMine;
}

// a member with no gear set
public static class AIGearSets { public static bool HasSet(int preset) => false; }

public static class AIInventory
{
    public static List<ContainedObjectsBuffer> MainBag = new List<ContainedObjectsBuffer>();
    public static List<(string name, int slot, ObjectType type)> GearSlotsList = new List<(string, int, ObjectType)>();
    public static Func<World, Entity, List<(string name, int slot, ObjectType type)>> OnGearSlots;
    public static Func<int, bool> OnReadFailSlot;
    public static void Reset() { MainBag.Clear(); GearSlotsList.Clear(); OnGearSlots = null; OnReadFailSlot = null; }
    public static int MainStart(World server, Entity player) => 0;
    public static int MainEnd(World server, Entity player)
    {
        if (MainBag.Count > 0) return MainBag.Count;
        return server != null && server.EntityManager.HasBuffer<ContainedObjectsBuffer>(player)
            ? server.EntityManager.GetBuffer<ContainedObjectsBuffer>(player, true).Length
            : 0;
    }
    public static List<(string name, int slot, ObjectType type, SlotKind kind, int preset)> SlotsFor(World server, Entity player, SlotAct act) =>
        (OnGearSlots != null ? OnGearSlots(server, player) : GearSlotsList).ConvertAll(x => (x.name, x.slot, x.type, SlotKind.Worn, 0));
    public static void GearSlotFacts(World server, Entity player, out List<StockWornSlotFact> worn, out List<string> empty)
    {
        worn = new List<StockWornSlotFact>(); empty = new List<string>();
        foreach (var s in SlotsFor(server, player, SlotAct.Wear)) if (Read(server, player, s.slot, out var x) && x.objectID == ObjectID.None) empty.Add(s.name);
    }
    public static string SlotName(World server, Entity player, int slot) => "슬롯 " + slot;
    public static bool Read(World server, Entity player, int i, out ContainedObjectsBuffer x)
    {
        if (OnReadFailSlot != null && OnReadFailSlot(i)) { x = default; return false; }
        if (MainBag.Count > 0)
        {
            if (i < 0 || i >= MainBag.Count) { x = default; return false; }
            x = MainBag[i];
            return true;
        }
        if (server == null || !server.IsCreated || !server.EntityManager.Exists(player) || !server.EntityManager.HasBuffer<ContainedObjectsBuffer>(player))
        {
            x = default;
            return false;
        }
        var buf = server.EntityManager.GetBuffer<ContainedObjectsBuffer>(player, true);
        if (i < 0 || i >= buf.Length) { x = default; return false; }
        x = buf[i];
        return true;
    }
    public static int Quantity(ContainedObjectsBuffer x) => x.objectID == ObjectID.None ? 0 : Math.Max(1, x.amount);
}

public static class AIFood
{
    public const int EatBelow = 75;
    public static Dictionary<ObjectID, int> HungerMap = new Dictionary<ObjectID, int>();
    public static List<(ObjectID id, int variation, int count, int hunger, string heal)> BagFoodList = new List<(ObjectID, int, int, int, string)>();
    public static int HungerAdd(World server, ObjectID id, int variation) =>
        HungerMap.TryGetValue(id, out int h) ? h : 0;
    public static List<(ObjectID id, int variation, int count, int hunger, string heal)> InBag(World server, Entity player) =>
        new List<(ObjectID, int, int, int, string)>(BagFoodList);
}

public static class AIMiningData { public const int Bare = 20; }

public static class AICraft
{
    public sealed class Station
    {
        public ObjectID id;
        public float3 pos;
    }
    public sealed class Mat { public ObjectID id; public int need, have; }
    public static List<Mat> Materials(World server, Entity player, ObjectID id, int n, Dictionary<ObjectID, int> invAll) => new List<Mat>();
    public static bool IsLockedByInactiveBossStatue(World server, Entity player, ObjectID item) => false;
    public static bool KnownRecipe(World server, Entity player, ObjectID id, out string at, bool recordWhy = true, ChainInput input = null) { at = ""; return false; }
    internal static ChainInput ChainInputFor(World server, Entity player, AIObservation withTiles = null, Dictionary<ObjectID, int> inv = null) => new ChainInput();
}

public static class AIBody
{
    public static int2 TileOf(float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z));
    public static float3 Pos(World server, Entity player) => default;
    public static Dictionary<ObjectID, int> MainCounts(World server, Entity player) => new Dictionary<ObjectID, int>();
    public static Dictionary<ObjectID, int> InventoryCounts(World server, Entity player) => new Dictionary<ObjectID, int>();
}

public sealed class AIObservation
{
    public sealed class DropItem
    {
        public ObjectID id;
        public int amount;
        public float dist;
    }
    public ObjectID equipped = ObjectID.None;
    public int equippedSlot = -1;
    public float3 pos;
    public int hunger = -1;
    public List<DropItem> items = new List<DropItem>();
}

public static class AIFoodSource
{
    public sealed class Info { public ObjectID food; public FoodSourceLook look; }
    public sealed class Entry
    {
        public Info info = new Info();
        public float3 pos;
        public float dist;
    }
    public static List<Entry> Entries = new List<Entry>();
    public static Func<List<Entry>> OnVisible;
    public static List<Entry> Visible(World server, Entity player, float3 pos, int max) => OnVisible != null ? OnVisible() : new List<Entry>(Entries);
}

public static class AIDrops
{
    public const int RootSource = -1;
    public sealed class Entry { public int source; public ObjectID item; }
    public static List<Entry> Entries = new List<Entry>();
    public static Func<List<Entry>> OnSeen;
    public static List<Entry> Seen() => OnSeen != null ? OnSeen() : new List<Entry>(Entries);
}

public static class AIMemory
{
    public sealed class Station { public ObjectID id; public int2 tile; public long seenUnix; }
    public sealed class Ore { public ObjectID ore; public long seenUnix; }
    public sealed class Boss { public ObjectID id; public int2 tile; public long seenUnix; }
    public static int LoadCalls;
    public static List<(int2 p, Ore ore)> Ores = new List<(int2, Ore)>();
    public static List<Boss> RememberedBosses = new List<Boss>();
    public static void Load() { LoadCalls++; }
    public static IEnumerable<(int2, Ore)> AllOres() => Ores;
    public static IEnumerable<Station> AllStations() => Array.Empty<Station>();
    public static IEnumerable<Boss> GetRememberedBosses() => RememberedBosses;
}

public static class AICombatBossRead
{
    public struct ActiveBossMarker
    {
        public ObjectID BossId;
        public float3 Pos;
    }

    public static List<ActiveBossMarker> ActiveMarkers = new List<ActiveBossMarker>();
    public static int CollectCalls;

    public static void CollectActiveBossMarkers(World server, List<ActiveBossMarker> dst)
    {
        CollectCalls++;
        if (dst == null) return;
        dst.AddRange(ActiveMarkers);
    }
}

public static class AIBasePlanPlace
{
    public static Func<int2, bool> OnInMain = _ => false;
    public static bool InMain(int2 t) => OnInMain(t);
}

public static class AIEdge
{
    public static bool PlanActive;
}

public static class AIFarm
{
    public sealed class Snap
    {
        public int plots, inView;
        public List<int2> empty = new List<int2>();
        public List<int2> emptyAll = new List<int2>();
        public List<int2> growing = new List<int2>();
        public List<int2> dry = new List<int2>();
        public List<int2> ripe = new List<int2>();
        public float nextRipe = -1f;
        public List<(ObjectID id, int count)> seeds = new List<(ObjectID, int)>();
        public ObjectID hoe = ObjectID.None;
        public ObjectID can = ObjectID.None;
        public int water, waterMax;
        public FarmPlanView plan;
    }

    public static List<int2> FieldTilesList = new List<int2>();
    public static List<int2> KnownWaterTiles = new List<int2>();
    public static List<int2> FieldTiles(float3 pos) => new List<int2>(FieldTilesList);
}

public static class AIPlaceGoal
{
    public static HashSet<ObjectID> CraftStations = new HashSet<ObjectID>();
    public static HashSet<ObjectID> MaintenanceFacilities = new HashSet<ObjectID> { ObjectID.SalvageAndRepairStation };
    public static HashSet<ObjectID> PowerFacilities = new HashSet<ObjectID>();
    public static bool IsCraftStation(World server, ObjectID id) => CraftStations.Contains(id);
    public static bool IsSharedBaseFacility(World server, ObjectID id)
        => CraftStations.Contains(id) || MaintenanceFacilities.Contains(id) || PowerFacilities.Contains(id);
}

public sealed class SeenPlayer
{
    public string name = "";
    public bool isAi;
    public float dist;
    public Compass heading;
    public int health, maxHealth;
    public MateDoing seenDoing;
}

#pragma warning disable 0649
internal sealed class ReportFacts
{
    public int OwnedMiningToolLevel;
    public List<(int id, int x, int y)> NoPathLive;
    public PeerBaseLivePayload PeerBaseLive;
    public GearCalcFacts GearCalc;
    public ReportFailRefSnapshot FailRefs;
    public long Unix;
    public AIObservation O = new AIObservation();
    public AIObservation OTiles;
    public bool HostInWorld = true;
    public float3 Host;
    public string HostName = "";
    public int HostStillSeconds;
    public List<string> Gather = new List<string>();
    public List<PlaceBossFact> BossPlaces;
    public List<string> HuntTargets = new List<string>();
    public List<string> TacticCodes;
    public List<SmeltAlertEvent> SmeltAlertEvents;
    public FindEventFacts FindAlertFacts;
    public List<OverlapAlertEvent> OverlapAlertEvents;
    public List<SmeltDeferredRowFact> SmeltDeferredRows;
    public BaseBoundaryFacts BoundaryFacts;
    public List<string> BaseGone;
    public IReadOnlyList<AvoidZone> AvoidZones;
    public MemoryFacts MemoryCounts;
    public List<CanDoCraftGroupFact> CraftGroups;
    public string CraftScope = "";
    public List<(ObjectID id, int count)> PlaceEntries;
    public List<string> NearStationKeys;
    public int CraftMore, PlaceMore;
    public AIFarm.Snap Farm;
    public FarmLastSeen FarmLastSeen;
    public string CanFarmWhy;
    public bool CanSleep;
    public bool CanExplore = true;
    public string ExploreNote = "";
    public CookFacts CookSnap;
    public List<SmeltCanDoStationFact> SmeltCanDoFacts;
    public List<SmeltStationFact> SmeltStationFacts;
    public Dictionary<string, SmeltUsablePair> SmeltUsable;
    public List<AICook.PotMem> KnownPots;
    public List<AIMemory.Station> MemoryStations;
    public List<AIMemory.Station> PlanStations;
    public List<AIMemory.Station> SharedStations;
    public List<(string id, bool main, int x, int y, long unix, string by)> WorldBases;
    public string BaseText;
    public int2 BaseTile;
    public (string id, bool main, int x, int y) StandingBase;
    public List<(ObjectID id, int variation, int count, int hunger, string heal)> BagFood;
    public int BagSafeEdibleCount;
    public List<BaseChestHealFood> BaseChestEdibleFoods;
    public bool BaseChestEdibleChecked;
    public List<VisibleFoodSourceFact> VisibleFoodSources;
    public List<DroppedFoodFact> DroppedFoods;
    public List<LearnedFoodFact> LearnedFoods;
    public bool VisibleFoodFailed, LearnedFoodFailed;
    public List<string> FarmFixNotes;
    public string FarmPlanText;
    public List<FarmTileFailFact> FarmTileFails;
    public int FarmWaterKnown;
    public PlacesFacts PlacesSnap;
    public ExpReportFacts ExperienceSnap;
    public List<SeenPlayer> Mates;
    public ReportStockFacts Stock;
    public string Trigger = "";
    public Dictionary<ObjectID, int> InvAll;
    public List<GearAlertEvent> GearAlertEvents;
    public int MaintUse;
    public bool MaintChanged;
    public RepairStationSnapshot RepairStation;
    public MaintainOptionsSnapshot MaintainOptions;
    public List<ReinforcePieceFact> ReinforceOptions;
    public FirstRepairSnapshot FirstRepair;
    public BagTidyDraft BagTidyDraft;
    public DeepGearFacts DeepGear;
    public WorldFarmDeepFacts FarmDeep;
    public WorldHubFacts HubPolicy;
    public GoalFacts Goal;
    public List<GearItem> GearItems;
    public GearSlotHistorySnapshot GearSlotHistory;
    public Entity LiveRepairStation = Entity.Null;
    public int2 LiveRepairTile;
    public List<ExpeditionLimitFact> PreparedExpeditionLimits;
    public bool PlanShortActiveOwnsGoal;
    public Dictionary<string, int> PlanShortCurrentMissing;
}

public sealed class AIAgent { public string Name = "fixture"; public static AIAgent Cur = new AIAgent(); }
public sealed class AIGoal { public bool IsReal; public GoalKind kind; public ObjectID item; }
public static class AIBrain
{
    public static AIGoal Goal = new AIGoal();
    public static DigExploreFact DigExploreResult = DigExploreFact.Inactive;
    public static ExecutionObsFact ExecutionObsResult;
    public static CraftPrepFacts PrepFactsResult;
    internal static DigExploreFact DigExploreSummary(World server, Entity player) => DigExploreResult;
    internal static ExecutionObsFact PeekExecutionObs(DigExploreFact dig)
        => ExecutionObsResult != null
            ? new ExecutionObsFact(ExecutionObsResult.Reason, ExecutionObsResult.SkillName, ExecutionObsResult.Key, ExecutionObsResult.IsLifeResult,
                ExecutionObsResult.GoalRev, ExecutionObsResult.GoalRef, ExecutionObsResult.Run, ExecutionObsResult.Unix,
                ExecutionObsResult.CurrentGoalRev, ExecutionObsResult.ActiveGoalRev, ExecutionObsResult.ActiveGoalRef,
                ExecutionObsResult.ActiveRun, ExecutionObsResult.ActiveSkillName, ExecutionObsResult.ActiveObservations, dig,
                ExecutionObsResult.TimelineSeq, ExecutionObsResult.ObsSeq)
            : new ExecutionObsFact("", "", "", false, -1, StepRefFact.None, 0, 0, 0, -1, StepRefFact.None, 0, "", null, dig);
    internal static CraftPrepFacts PeekPrepFacts(bool activePlanOwnsGoal, IReadOnlyDictionary<string, int> planShortCurrentMissing)
        => PrepFactsResult != null
            ? new CraftPrepFacts(PrepFactsResult.HasRealGoal, PrepFactsResult.GoalRev, PrepFactsResult.CurrentGoalRev, PrepFactsResult.Entries, activePlanOwnsGoal, planShortCurrentMissing)
            : CraftPrepFacts.Empty;
    public static void ResetObsStub() { DigExploreResult = DigExploreFact.Inactive; ExecutionObsResult = null; PrepFactsResult = null; }
}
public static class AIExpedition
{
    public static ExpeditionObsFact UpperObsResult = ExpeditionObsFact.Empty;
    internal static ExpeditionObsFact PeekUpperObs(HashSet<string> planItems, List<ExpeditionLimitFact> limits, int ownedMiningToolLevel) => UpperObsResult ?? ExpeditionObsFact.Empty;
}
public static class AILife
{
    public static LifeObsFact UpperObsResult = LifeObsFact.Empty;
    internal static LifeObsFact PeekUpperObs() => UpperObsResult ?? LifeObsFact.Empty;
}
public static class AIGoals
{
    public static GoalObsFact ObsResult = GoalObsFact.Empty;
    internal static GoalObsFact PeekObs() => ObsResult ?? GoalObsFact.Empty;
}
public static class AIPlanner
{
    public sealed class State { public AIPlanQueue Plan = new AIPlanQueue(); public AIHostOrders Orders = new AIHostOrders(); }
    public static State Cur = new State();
    public static GearSlotHistoryRing History = new GearSlotHistoryRing();
    public static List<string> PlanAndExtraItems = new List<string>();
    public static void RecordGearSlotHistory(Action<GearSlotHistoryRing, long> record) => record?.Invoke(History, 1000);
    internal static IReadOnlyList<string> PeekPlanAndExtraItems() => PlanAndExtraItems;
}
public static class AITunnel { public static bool KnownBonus(World w, ObjectID id, int v, out int bonus, out string note) { bonus = 0; note = ""; return false; } }
public static class AIVitals { public static bool WeaponData(World w, ObjectID id, out int dmg, out string note, int v = 0) { dmg = 0; note = ""; return false; } }
public static class AIShare
{
    public sealed class UsableRow { public int MineChestNow; }
    public static ShareBoard Board = new ShareBoard();
    public static UsableRow Usable(string name) => new UsableRow();
}
public static class AIFirstRepair
{
    public static bool BoardStationInBase() => false;
    public static bool MemoryStationInBase() => false;
}
public sealed class MaintenanceCost { public ObjectID Item; public int Needed, Available; public bool ToGet => Available < Needed; }
public sealed class MaintenanceRequest
{
    public string Mode = "", Where = "";
    public World World;
    public Entity Player;
    public int SourceSlot = -1, InputSlot = -1;
    public ContainedObjectsBuffer BeforeItem;
    public int ExpectedScrap;
    public List<MaintenanceCost> Costs = new List<MaintenanceCost>();
    public List<(ObjectID item, int min, int max)> Parts = new List<(ObjectID, int, int)>();
}
public sealed class AIInventoryMove
{
    public Entity fromEntity, toEntity;
    public int from, to;
    public ContainedObjectsBuffer beforeFrom, beforeTo;
    public bool IsFloorMove, IsBagAmountMove, UsesSingleSlotQuantity;
    public InventoryMoveSlotInfo ToSlotInfo(Entity player, bool durFrom, bool durTo) => default;
}
public static partial class AIMaintenance
{
    public sealed class Pending
    {
        public long Run;
        public MaintenanceRequest Request;
        public ContainedObjectsBuffer Current;
        public bool PutConfirmed, Upgraded, TakeConfirmed, Posted;
        public string PostedKind = "", Observation = "", Lost, AutoNote = "", Leftover;
        public int RetainRunId;
    }
    public sealed class State
    {
        public Pending Pending, Repair, Salvage;
        public int LastResultRev = -1;
        public MaintenanceShortageFact LastShortage;
        public MaintenanceResultFact LastResultFact;
    }
    public static readonly Dictionary<AIAgent, State> States = new Dictionary<AIAgent, State>();
    public static void Reset() { States.Clear(); _optSig.Clear(); }
    static Entity RepairStationKnown(World w, Entity p, out int2 tile) { tile = default; return Entity.Null; }
    internal static List<(string where, ObjectID id, int2 tile, Entity visibleEntity, bool inView, long seenUnix)> KnownStationsFor(World w, Entity p, string mode) => new List<(string, ObjectID, int2, Entity, bool, long)>();
    static ScrapHave ScrapHad(World w, Entity p) => new ScrapHave();
    static List<SalvageOption> SalvageOptions(World w, Entity p) => new List<SalvageOption>();
    static int RepairCostOf(World w, Entity p, ContainedObjectsBuffer item, int slot, int max, Entity st, int2 tile, out bool byGame) { byGame = false; return -1; }
    static string SalvageKind(World w, ContainedObjectsBuffer item) => "unsupported";
    static bool SalvageExpect(World w, ContainedObjectsBuffer item, MaintenanceRequest req, out string why) { why = ""; return false; }
}
