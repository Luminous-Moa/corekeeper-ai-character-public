// 공용생활 boundary (검수 impl-2 9): AIShare as the smelt code calls it, alone in the world — no other member, nothing owed, no
// backed share, no claim; the take split and the press checks then decide as before (craftscript is off in this harness anyway).
// The rules themselves are core-tests' (SHARE / DRAW); this only lets the production AISmelt compile and run here.
using System.Collections.Generic;
using Unity.Entities;

public static class AIShare
{
    public static readonly List<string> Calls = new List<string>();
    public static void TakeSeen(string where) => Calls.Add("TakeSeen " + where);
    public static void TakeSent(string item, string where, int n) => Calls.Add($"TakeSent {item} {where} {n}");
    public static string NoteOwed(string item, int n, string where, string toChest, bool clear) { Calls.Add($"NoteOwed {item} {n}"); return ""; }
    public static bool InSharedBase(int x, int y) => true;
    public static void BackedAt(string item, string where, out int myNow, out int myComing, out int othersNow, out int othersComing) { myNow = myComing = othersNow = othersComing = 0; }
    public static bool HeldByOthers(string item) => false;
    public static ShareCount Usable(string item) => new ShareCount();
    public static bool WalkNeed(string item, string station, out int stepTake, out int later, out bool atStation) { stepTake = later = 0; atStation = false; return false; }
    public static ShareChestSpot DepositChestForStation(World server, Entity player, ObjectID item, float fromX, float fromY, int sx, int sy) => null;
    public static int DepositRoom(ShareChestSpot spot, ObjectID item) => 0;
    public static void MarkStepOwed(IList<(string item, int n)> items, string station = null) => Calls.Add("MarkStepOwed " + (items?.Count ?? 0));
    public static long PressAvailable(string input, int sx, int sy, int bag, int near, int needUnits, out string why) { why = null; return (long)bag + near; }
    public static int OwedCount(string item) => 0;
    public static bool MustDepositBeforeUse(string item, int need, int bag) => false;
    public static void DepositFirst(string item, string why) => Calls.Add("DepositFirst " + item);
}
