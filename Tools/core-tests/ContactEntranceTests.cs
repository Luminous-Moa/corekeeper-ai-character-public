// TCE: the way in through a neighbouring area (travelpp-review-1 3, 9판 B3: 'neighbouring area (들어온 길)' 0 times in 72
// contact-exit lines; the contact exit back, one cell away, won the gather script's pick). TravelSkill set the last cell
// outside its area only on a connector cell, so stepping from one area straight into a neighbouring one kept an older
// connector cell and the contact exit back was never the way in (AIAreaRules.IsEntrance: AreaIndex -1 never matched).
// AIAreaRules.LastOutsideOnEntry: entering an area from a cell of another area, that cell is the last cell outside.
using System;
using System.Collections.Generic;
using System.IO;

public static class ContactEntranceTests
{
    // two 11x11 rooms side by side, a one-cell gap in the wall between them (one area each, in contact)
    static bool? Rooms(AITravelRules.Cell c)
    {
        if (c.X < -14 || c.X > 12 || c.Y < -7 || c.Y > 7) return null;
        if (c.Y < -5 || c.Y > 5) return false;
        if (c.X >= -12 && c.X <= -2 || c.X >= 0 && c.X <= 10) return true;
        if (c.X == -1) return c.Y == 0;
        return false;
    }
    public static void Run()
    {
        var map = AIAreaRules.Analyze(new AITravelRules.Cell(-7, 0), Rooms, roomModel: false);   // 이동탐험 커밋 3: the two rooms (121 + 121 cells) are one room with the room model (ROOM 11); this check is about two areas in contact
        var a = map.AreaAt(new AITravelRules.Cell(-7, 0)); var b = map.AreaAt(new AITravelRules.Cell(5, 0));
        Program.Check(a != null && b != null && a != b, $"TCE map: two rooms are two areas (areas {map.Areas.Count})");
        if (a == null || b == null || a == b) return;
        var back = b.Exits.Find(e => e.Kind == AIAreaRules.ExitKind.Contact && e.ToArea == a.Index);
        Program.Check(back != null, $"TCE map: B has a contact exit back to A ({string.Join(" ", b.Exits.ConvertAll(e => e.Kind + "->" + e.ToArea))})");
        if (back == null) return;
        // the run came along a corridor earlier (last cell outside = a connector cell, here off any area), crossed A, stepped into B
        var oldOutside = new AITravelRules.Cell(40, 40); var prev = new AITravelRules.Cell(-1, 0); var at = new AITravelRules.Cell(0, 0);
        bool before = AIAreaRules.IsEntrance(map, back, oldOutside, at);
        var now = AIAreaRules.LastOutsideOnEntry(map, prev, oldOutside, b.Index);
        bool after = AIAreaRules.IsEntrance(map, back, now, at);
        Program.Check(!before && after && now.Equals(prev),
            $"TCE contact way in: stepping from A into B, the contact exit back to A is the way in — before {before} (last outside stayed {oldOutside.X},{oldOutside.Y}), now {after} (last outside {now.X},{now.Y})");
        // a last cell outside inside the neighbouring area but not on the exit's mouth (a diagonal step, a wide border) still names that area
        Program.Check(AIAreaRules.IsEntrance(map, back, new AITravelRules.Cell(-5, 0), at), "TCE contact by area: a last cell outside deeper in A still makes the contact exit back the way in");
        // from a connector cell (off any area) or within the same area: the last cell outside stays
        var keep1 = AIAreaRules.LastOutsideOnEntry(map, new AITravelRules.Cell(40, 40), new AITravelRules.Cell(41, 40), b.Index);
        var keep2 = AIAreaRules.LastOutsideOnEntry(map, new AITravelRules.Cell(4, 0), oldOutside, b.Index);
        Program.Check(keep1.Equals(new AITravelRules.Cell(41, 40)) && keep2.Equals(oldOutside), "TCE keeps: a step from a connector cell or from inside the same area does not move the last cell outside");
        // the gather script then does not take the way in as new ground: the back exit one cell away no longer wins (실기 1 B3 rule)
        var st = new GatherScriptState(3);
        GatherRow Row(int gx, int gy, int steps, int path, bool entrance) => new GatherRow { Kind = "travel_turn", Key = $"travel:turn:80:1#{gx}#{gy}:{gx},{gy}", Dist = steps,
            ExKey = GatherScriptState.ExKeyOf("travel_turn", $"travel:turn:80:1#{gx}#{gy}:{gx},{gy}", "Wood", gx, gy), X = gx, Y = gy, ExitMark = AIExploreJudge.ExitNew,
            Path = path, GateSteps = steps, FX = gx * 10, FY = gy * 10, HasFrontier = true, Entrance = entrance };
        GatherFacts F(float t) => new GatherFacts { Now = t, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f, GoalCount = 0, SeenCells = 100 };
        var rowsOld = new List<GatherRow> { Row(-1, 0, 1, 20, false), Row(10, 4, 9, 30, false) };
        var rowsNew = new List<GatherRow> { Row(-1, 0, 1, 20, true), Row(10, 4, 9, 30, false) };
        var pOld = new GatherScriptState(3).Decide(rowsOld, F(10f), GatherScriptParams.Default);
        var pNew = st.Decide(rowsNew, F(10f), GatherScriptParams.Default);
        string G(List<GatherRow> r, GatherPick p) => p.Index < 0 ? "none" : $"{r[p.Index].X},{r[p.Index].Y}";
        Program.Check(G(rowsOld, pOld) == "-1,0" && G(rowsNew, pNew) == "10,4",
            $"TCE gather pick: unmarked, the contact exit back one cell away wins ({G(rowsOld, pOld)}); marked as the way in, the way ahead is taken ({G(rowsNew, pNew)})");
        var src = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITravel.cs"));
        Program.Check(src.Contains("_lastOutside = AIAreaRules.LastOutsideOnEntry(map, _prevCell, _lastOutside, area.Index);") && src.Contains("=> AIAreaRules.IsEntrance(map, e, _lastOutside, _at);"),
            "TCE wiring: TravelSkill moves the last cell outside on entering from a neighbouring area and reads the way in through AIAreaRules.IsEntrance");
    }
}
