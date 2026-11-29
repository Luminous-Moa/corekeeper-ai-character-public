// BASEWIDENREVIEW4 (X22): 기지 넓히기 1차 — the narrow re-review review-impl3.md fixed: a door a door_wait hung on the edge stays an edge door
// across a restart (꼭D: the exit item hung, the X1 ~ X7 move done once and marked), and a door in a bag whose source was refused no longer holds
// the craft goal for ever (꼭E: the bag's refusal cleared when the 30 min count ends, a refused bag counted as one of the 3, then told once).
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX22() { X22Hung(); X22Bag(); }

    // 꼭D: an exit left open (door_wait on its spot), the spot held on the new edge, a door hung there by the door_wait; memory.json read again
    static void X22Hung()
    {
        var d1 = Dug(new (int, int)[0], Rect(11, -1, 11, 1), BasePlanDig.Done); d1.Id = "d1"; d1.Phase = AIBaseWiden.Done;
        d1.LostDoors.Add(new WidenLostDoor { Kind = WidenLostDoor.Inside, State = WidenLostDoor.Open, HasSpot = true, SX = 2, SY = 10 });
        var r = Rec(d1); var w = new WidenDoorWait { X = 2, Y = 10, Item = "WoodDoor", Dig = "d1" }; r.DoorWait.Add(w);
        bool hung = AIBaseWiden.WaitHung(r, w);
        var doors = new List<(int x, int y)> { (2, 10) };
        var m = AIBaseWiden.WidenMigrate(r, doors, new HashSet<(int x, int y)>());
        Program.Check(hung && r.DoorWait.Count == 0 && d1.LostDoors[0].State == WidenLostDoor.Hung && m.widen.SequenceEqual(new[] { (2, 10) }) && m.drop.Count == 0
                      && AIBaseWiden.WidenPlaces(r).Contains((2, 10)),
            "BASEWIDENREVIEW4 꼭D: a door_wait hangs its door on the edge — the exit item becomes hung, so a memory read again keeps that door an edge door (a gone door is a DoorGone breach, repaired, said), the spot still a widen place");
        Program.Check(!AIBaseWiden.WidenMovedAlready(false, 0) && AIBaseWiden.WidenMovedAlready(true, 0) && AIBaseWiden.WidenMovedAlready(false, 4),
            "BASEWIDENREVIEW4 꼭D: the X1 ~ X7 move runs once — a file with no mark and no widen places (an X1 ~ X7 file) is moved; a marked file or one with widen places (X8 on) never again");
        string edge = NoComments(Src("AIEdge.cs")), door = NoComments(Src("AIBaseWidenDoorRun.cs")), mem = NoComments(Src("AIMemory.cs"));
        string imp = Body(edge, "public static void Import("), mig = Body(edge, "public static void WidenMigrate("), hb = Body(door, "BodyInput Hung(");
        Program.Check(imp.Contains("s.widenMoved = AIBaseWiden.WidenMovedAlready(d.edgeWidenMoved != 0, d.edgeWiden == null ? 0 : d.edgeWiden.Length);") && !imp.Contains("s.widenMoved = false;")
                      && Body(edge, "public static void Export(").Contains("d.edgeWidenMoved = s.widenMoved ? 1 : 0;") && mem.Contains("public int edgeWidenMoved;")
                      && mig.IndexOf("s.widenMoved = true;", StringComparison.Ordinal) < mig.IndexOf("AIMemory.MarkDirty();", StringComparison.Ordinal)
                      && hb.Contains("AIBaseWiden.WaitHung(rec, _wait);") && !hb.Contains("rec.DoorWait.Remove(_wait);"),
            "BASEWIDENREVIEW4 꼭D wiring: the move mark saved in memory.json (read: marked or widen places held), the door_wait hang marks the exit item hung");
    }

    // 꼭E: a member's bag holds a door; the cheap check failed on it once (bag:M refused) — the craft goal's count must still end
    static void X22Bag()
    {
        var bag = new DoorFacts(); bag.Bags.Add(("Near", 1));
        var w = new WidenDoorWait { X = 4, Y = 10, Item = "WoodDoor", Craft = AIBaseWiden.CraftAgain, CraftAt = U, CraftN = 1, Skip = { "bag:Near", "chest:3,4" } };
        string held0 = AIBaseWiden.CraftHeld(w, bag);
        string wait = AIBaseWiden.CraftWatch(w, U + 1799, null); bool stillSkipped = w.Skip.Contains("bag:Near");
        string want = AIBaseWiden.CraftWatch(w, U + 1800, null);
        bool cleared = want == "want" && !w.Skip.Contains("bag:Near") && w.Skip.Contains("chest:3,4") && AIBaseWiden.DoorWaitSources(w, bag).Contains("bag:Near");
        string fresh = AIBaseWiden.CraftHeld(w, bag);
        Program.Check(held0 == AIBaseWiden.HeldRefused && wait == "" && stillSkipped && cleared && fresh == AIBaseWiden.HeldDoor && !AIBaseWiden.CraftGive(w, bag),
            "BASEWIDENREVIEW4 꼭E: a bag door refused once — when the 30 min count ends its refusal is cleared (a chest refused by the host stays), the cheap check takes that door again, no goal meanwhile (no second door)");
        AIBaseWiden.DoorWaitSkip(w, "bag:Near");
        string refused = AIBaseWiden.CraftHeld(w, bag); AIBaseWiden.CraftRefused(w, U + 1900);
        bool counted = refused == AIBaseWiden.HeldRefused && w.Craft == AIBaseWiden.CraftAgain && w.CraftAt == U + 1900 && w.CraftN == 2;
        AIBaseWiden.CraftWatch(w, U + 3700, null); AIBaseWiden.DoorWaitSkip(w, "bag:Near"); AIBaseWiden.CraftRefused(w, U + 3800);
        string up = AIBaseWiden.CraftWatch(w, U + 5600, null); bool upCleared = !w.Skip.Contains("bag:Near");
        string after = AIBaseWiden.CraftWatch(w, U + 99999, null);
        Program.Check(counted && w.CraftN == 3 && up == "gaveup" && w.Craft == AIBaseWiden.CraftGaveUp && upCleared && after == "",
            "BASEWIDENREVIEW4 꼭E: the bag refused again after the count — counted as one of the 3 (again, 30 min); 3 reached → given up, told once, the bag tried once more by the cheap check (its 3 failures drop the spot, told)");
        var nv = new WidenDoorWait { X = 4, Y = 10, Craft = "never", CraftAt = U, Skip = { "bag:Near" } };
        AIBaseWiden.CraftJudged(nv, "want", U + 300);
        var first = new WidenDoorWait { X = 4, Y = 10, Craft = "judge", Skip = { "bag:Near" } };
        AIBaseWiden.CraftJudged(first, "want", U);
        var still = new WidenDoorWait { X = 4, Y = 10, Craft = "never", CraftAt = U, Skip = { "bag:Near" } };
        AIBaseWiden.CraftJudged(still, "never", U + 300);
        Program.Check(nv.Craft == "want" && !nv.Skip.Contains("bag:Near") && first.Craft == "want" && !first.Skip.Contains("bag:Near") && still.Skip.Contains("bag:Near"),
            "BASEWIDENREVIEW4 꼭E: a craft judged 'can make' (first, or a never made again) clears the bags' refusals too — a still-never leaves them");
        string door = NoComments(Src("AIBaseWidenDoorRun.cs")), turn = Body(door, "static bool CraftTurn(");
        Program.Check(turn.Contains("string held = AIBaseWiden.CraftHeld(w, Facts(server, player, null, members, (w.X, w.Y), w.Item, false));")
                      && turn.IndexOf("AIBaseWiden.CraftRefused(w, unix);", StringComparison.Ordinal) > turn.IndexOf("string held =", StringComparison.Ordinal)
                      && turn.IndexOf("if (held != \"\") return false;", StringComparison.Ordinal) < turn.IndexOf("AIGoals.SetGoal(", StringComparison.Ordinal)
                      && door.Contains("string cheap = key + \"|\" + Me;") && door.Contains("_cheapAt[cheap] = unix + 60;"),
            "BASEWIDENREVIEW4 꼭E wiring: a refused bag door counted as a try before any goal; the cheap check's minute is each member's own (another member's tick first never hides this member's bag door)");
    }
}
