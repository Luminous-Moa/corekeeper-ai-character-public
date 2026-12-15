// The smelt adapter starts without claims or backed shares. Tests set the hooks below to supply other members' shares.
// AISmelt reads them with the production craft-script setting and applies the linked split and press rules.
using System.Collections.Generic;
using Unity.Entities;

public static class AIShare
{
    public static readonly List<string> Calls = new List<string>();
    public static bool SmeltOrderOn;
    public static readonly SmeltOrderBook Order = new SmeltOrderBook();
    public static readonly ShareRegistry Registry = new ShareRegistry();
    public static void TakeSeen(string where) => Calls.Add("TakeSeen " + where);
    public static void TakeSent(string item, string where, int n) => Calls.Add($"TakeSent {item} {where} {n}");
    public static OwedBatchSnap NoteOwed(string item, int n, string where, string toChest, bool clear) { Calls.Add($"NoteOwed {item} {n}"); return null; }
    // This fixture has no public claims. Forward the actual order book's moved shares to the step-result code.
    public static OwedBatchSnap NoteOwedOrder(string item, SmeltOrderTook took, string where, string toChest)
    {
        Calls.Add($"NoteOwedOrder {item} {took.MovedAll} {where}");
        return took.MovedAll == 0 ? null : new OwedBatchSnap(item, took.MovedAll,
            took.Moved.ConvertAll(p => new OwedPartSnap(p.Member, p.N, moved: true, surplus: false)));
    }
    public static bool InSharedBase(int x, int y) => true;
    public static System.Func<string, string, (int myNow, int myComing, int othersNow, int othersComing)> BackedAtHook;
    public static void BackedAt(string item, string where, out int myNow, out int myComing, out int othersNow, out int othersComing)
    {
        if (BackedAtHook != null) { var r = BackedAtHook(item, where); myNow = r.myNow; myComing = r.myComing; othersNow = r.othersNow; othersComing = r.othersComing; return; }
        myNow = myComing = othersNow = othersComing = 0;
    }
    public static bool HeldByOthers(string item) => false;
    public static System.Func<string, ShareCount> UsableHook;
    public static ShareCount Usable(string item) => UsableHook != null ? UsableHook(item) : new ShareCount();
    public static System.Func<string, ShareStock> StockOfHook;
    public static ShareStock StockOf(string item) => StockOfHook != null ? StockOfHook(item) : new ShareStock();
    public static int MyPublishedNow(string item, string station) => 0;
    public static int OthersPublishedNow(string item, string station) => 0;
    public static System.Func<string, string, int, int, int, SmeltAlloc> OrderAllocHook;
    public static SmeltAlloc OrderAlloc(string station, string item, int outN, int coming, int transit)
        => OrderAllocHook != null ? OrderAllocHook(station, item, outN, coming, transit) : new SmeltAlloc();
    public static SmeltLineState OrderStateOf(SmeltOrderEntry e) => SmeltLineState.Away;
    public static System.Func<string, string, (List<(string chest, int cut, int whole)> chests, int inBag, string bagChest)> OrderReservedHook;
    public static void OrderReserved(string item, string station, out List<(string chest, int cut, int whole)> chests, out int inBag, out string bagChest)
    {
        if (OrderReservedHook != null) { var r = OrderReservedHook(item, station); chests = r.chests; inBag = r.inBag; bagChest = r.bagChest; return; }
        chests = new List<(string, int, int)>(); inBag = 0; bagChest = "";
    }
    public static int Whole(List<(string chest, int cut, int whole)> chests) => 0;
    public static bool WalkNeed(string item, string station, out int stepTake, out int later, out bool atStation) { stepTake = later = 0; atStation = false; return false; }
    public static ShareChestSpot DepositChestForStation(World server, Entity player, ObjectID item, float fromX, float fromY, int sx, int sy) => null;
    public static int DepositRoom(ShareChestSpot spot, ObjectID item) => 0;
    public static void MarkStepOwed(IList<(string item, int n)> items, string station = null)
    {
        foreach (var entry in items) Calls.Add($"MarkStepOwed {entry.item} {entry.n} {station}");
    }
    public static long PressAvailable(string input, int sx, int sy, int bag, int near, int needUnits, out string why) { why = null; return (long)bag + near; }
    public static int OwedCount(string item) => 0;
    public static bool MustDepositBeforeUse(string item, int need, int bag) => false;
    public static void DepositFirst(string item, string why) => Calls.Add("DepositFirst " + item);
    public static bool IsBaseGone(string key, long seenUnix) => false;
    public static readonly ShareBoard Board = new ShareBoard();
    public static readonly BaseStationState StationState = new BaseStationState();
    public static System.Func<int, int, string> BaseOfHook;
    public static List<BoardStation> BaseBoardStations(System.Func<BoardStation, bool> filter = null)
    {
        var list = new List<BoardStation>();
        if (BaseOfHook == null) return list;
        foreach (var s in Board.Stations.Values)
        {
            if (s == null || BaseOfHook(s.X, s.Y) == null) continue;
            if (filter != null && !filter(s)) continue;
            list.Add(s);
        }
        list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        return list;
    }
    public static bool RecordBaseStationReportState(BoardStation state)
        => BaseOfHook != null && AIBaseStationSync.RecordReportState(Board, StationState, state, BaseOfHook);
    public static bool TryGetBaseStationReportState(string key, out BoardStation state, out bool freshRead)
    {
        if (BaseOfHook == null) { state = null; freshRead = false; return false; }
        return AIBaseStationSync.TryGetReportState(Board, StationState, key, BaseOfHook, out state, out freshRead);
    }
}
