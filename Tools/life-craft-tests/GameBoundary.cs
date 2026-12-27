using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
// The game-side features the linked production files call in this one-member fixture: no other member and no shares,
// empty base stock table, no chest sorting, the world's bases unset (the main base is the core (0,0)), no doors or objects
// in view, no durability in the fake DB. Each feature has its own tests.

// shares between members: no other member holds or is owed anything here
public static class AIShare
{
    public static readonly ShareBoard Board = new ShareBoard();
    public static long NowUnixMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public static List<DrawShort> ChestDrawCheck(IList<DrawNeed> needs) => new List<DrawShort>();
    public static ShareCount UsableNear(string item) => default;
    public static ShareCount Usable(string item) => default;
    public static int ChestTakeAllowed(string item, int cx, int cy, int inChest, int want, out string why, bool record = true, bool ignoreNoWay = false) { why = null; return want; }
    public static void DepositFirst(string item, string why) { }
    public static bool HeldByOthers(string item) => false;
    public static bool MustDepositBeforeUse(string item, int need, int bag) => false;
    public static int NearShared(string item, int sx, int sy, int near) => 0;
    public static void NoteGaveAway(World world, Entity player, ObjectID item, int n, string receiver, int fromSlot = -1, int variation = 0) { }
    public static void NoteStored(World world, Entity chest, ObjectID item, int n, int fromSlot = -1, int variation = 0, int chestSlot = -1) { }
    internal static string SalvageKeptAt(World world, Entity chest, int chestSlot, ObjectID item, int variation, GearFacts matched) => null;
    public static void NoteTaken(World world, Entity chest, ObjectID item, int n, bool skipUnusedMark = false, int toSlot = -1, int chestSlot = -1, int variation = 0) { }
    internal static ChestRoleTable UnusedMainRoles(World server, out string mainId) { mainId = null; return null; }
    public static int OwedCount(string item) => 0;
    internal static bool PickupDoneShort(string item, string chest, int want, int moved, out string note) { note = null; return false; }
    public static bool PrepStoreOk(World server, int x, int y) => true;
    public static bool QuickStackOff(World world, IList<Entity> chests) => false;
    public static bool SameBase(float x, float y, float x2, float y2) => AIShareBases.SameBase(SharedBases(), x, y, x2, y2);
    public static List<ShareBase> SharedBases() { var l = new List<ShareBase>(); foreach (var b in AIBase.WorldBases()) l.Add(new ShareBase(b.id, b.main, b.x, b.y)); return l; }
    public static bool TakeCutSince(string item, long sinceMs, out string where, out int othersHeld) { where = null; othersHeld = 0; return false; }
    public static bool IsBaseGone(string key, long seenUnix) => Board.IsGoneAfter(key, seenUnix * 1000L);
    public static List<BoardStation> BaseBoardStations(Func<BoardStation, bool> filter = null)
    {
        var l = new List<BoardStation>();
        foreach (var s in Board.Stations.Values) if (s != null && (filter == null || filter(s))) l.Add(s);
        l.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        return l;
    }
}

// the base stock table: never read here (basestock.on off)
public static class AITestSwitches { public static bool ChestSortActive; }
public static class AIBaseStockReader
{
    public static readonly BaseStockState State = new BaseStockState();
    public static void ReadOne(World server, Entity chest, string why) { }
    public static string BaseOf(int x, int y) => null;
}

// the chest memory as the production AIBase gives it with basestock.on off, and the world's bases with none set
public static partial class AIBase
{
    public const float StandRadius = AIShareRules.BaseChestRadius;
    static readonly AIWorldBaseSet _bases = new AIWorldBaseSet();
    static AIWorldBaseSet Bases() => _bases;
    public static List<ChestMem> KnownChests() => OwnChests();
    internal static int ChestVer => 0;
    public static List<(string id, bool main, int x, int y, long unix, string by)> WorldBases() => Bases().List();
    internal static bool InPickedBase(string where, int2 tile) => AIBasePick.Parse(where, out bool main, out int x, out int y) && Bases().InPickedBase(main, x, y, tile.x, tile.y, StandRadius, out _);
    internal static bool InMainBase(int2 tile) => InPickedBase(AIBasePick.Main, tile);
    internal static bool PickedBaseKnown(string where) { if (!AIBasePick.Parse(where, out bool main, out int x, out int y)) return false; Bases().InPickedBase(main, x, y, 0, 0, 0, out bool known); return known; }
    internal static void ErrandEnded(int2 tile, string why, AIGoal startedUnder, bool failed, ErrandFailKind kind = ErrandFailKind.Other, string errandKey = "", bool unseen = false, string errandMode = "", ObjectID errandItem = ObjectID.None) { }
}

// the remembered chest's entity in view: the chests in view with its kind and tile (the production pairing is a cache of this answer)
public static class AIChestPair
{
    public struct PickScope : IDisposable { public void Dispose() { } }
    public static PickScope Pick(World world, Entity player) => default;
    public static AIBase.ChestView Visible(World world, Entity player, AIBase.ChestMem memory, bool own = true)
    {
        if (memory == null || world == null) return null;
        return AIBase.ChestsInView(world, player).Find(c => c.id == memory.id && math.all(AIBody.TileOf(c.pos) == memory.tile) && (!own || AIBase.Own(c) != null));
    }
}

public static partial class AIApproach
{
    public static Route FirstImmediate(World w, Entity p, List<int2> targets, out int2 stand, out string why) => FirstCached(w, p, targets, out stand, out why);
}

public static partial class AITravel
{
    public static bool Known(int2 t) => true;
    public static int ObservedCount => 0;
}
public static partial class AIMemory
{
    public static int SeenCount => 0;
}
public static partial class AIGearState
{
    public static readonly Dictionary<ObjectID, int> TestMaxDurability = new Dictionary<ObjectID, int>();
    public static int MaxDurability(ContainedObjectsBuffer x) => TestMaxDurability.TryGetValue(x.objectID, out int m) ? m : 0;
}
public static class AIFood { public static bool ShouldStopUseOnFullHunger(World server, Entity player, ObjectID id, int variation, int consumedSoFar, int goalCount) => false; }
public static class AIExperience {
    public static readonly System.Collections.Generic.List<string> Confirmations = new System.Collections.Generic.List<string>();
    public static string OpenRunId = "";
    public static string CurrentOpenRunId() => OpenRunId;
    public static void ChestOk(string postedRun, string mode, string item, int2 tile) { }
    public static void FacilityOk(AIGoal goal, string mode, string item, string where) => Confirmations.Add(item + "|" + where);
    public static void Ate(World server, Entity player, ObjectID id, int variation, int n = 1) { } }
public static class AIEdge { public static int2 StandTile(World server, float3 pos) => AIBody.TileOf(pos); public static bool IsProtectedRoot(int2 t) => false; public static bool PassDoorTile(int2 t) => false; }
public static class RootSkill { public static Func<int2, bool> TestRoots; public static bool IsRoot(AITileReader tr, int2 t) => TestRoots != null && TestRoots(t); }
public static class AIFarm { public struct Crop { } public static Dictionary<int2, Crop> CropsInView(World server, float3 me) => new Dictionary<int2, Crop>(); }
public struct DoorFact
{
    public Entity Entity;
    public ObjectID Id;
    public int2 Tile;
    public int Variation;
    public DoorKind Kind;
    public bool IsOpen;
    public bool IsPowered;
    public bool IsActivating;
    public bool IsIndestructible;
    public bool HasAutoTrigger;
    public bool CircuitInspected;
    public int2 TriggerTile;
    public float TriggerRadius;
    public string CircuitNote;
}
public static class AIObjects
{
    public static HashSet<int2> TestBlocked;
    public static HashSet<int2> BlockedInView(World server, Entity player, out string note) { note = null; return TestBlocked != null ? new HashSet<int2>(TestBlocked) : new HashSet<int2>(); }
    public static HashSet<int2> BlockedStaticInView(World server, Entity player) => BlockedInView(server, player, out _);
}
public static class AIDoorFacts
{
    public static Dictionary<int2, (Entity e, ObjectID id, int variation)> InWindowLastByTile(World server, int2 center, int radius) => new Dictionary<int2, (Entity e, ObjectID id, int variation)>();
    public static Dictionary<int2, DoorFact> InWindowFactsLastByTile(World server, int2 center, int radius) => new Dictionary<int2, DoorFact>();
}
public static partial class AITeammates { internal static string PlayerName(EntityManager em, Entity e) => "fixture"; }
public struct AutoPickUpItemCD { public float pickupDistance; }
public static partial class AIBrain { public const float ExecutionReviewSeconds = 2f; }   // the skill's waiting-observation refresh period
