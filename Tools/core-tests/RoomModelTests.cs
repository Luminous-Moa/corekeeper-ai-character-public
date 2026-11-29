// ROOM: the room model of the area analysis (이동탐험-설계 1-4, 커밋 3) — B 섬 무시 (AIAreaRules.IslandMaxCells 9) and
// F 크기 상한 묶기 (AIAreaRules.RoomJoinCells 300), both inside AIAreaRules.Analyze, both off with roomModel false
// (no AIPlayers/roommodel.on). Hand maps for the design's cases 1~9; case 10 (the C# analysis against the JS port the model
// was measured with) on the 07:19 base at three times (fixtures/room, cut to the seen cells) — the large maps are not in
// the repository: Tools/core-tests/room-windows.mjs writes them out and `--room-check <dir>` prints the table and the times.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public static partial class RoomModelTests
{
    // a hand map: cells not set are not seen. Carve = walkable, with a wall on every cell around it that is not set yet
    sealed class Canvas
    {
        readonly Dictionary<AITravelRules.Cell, bool> _m = new Dictionary<AITravelRules.Cell, bool>();
        readonly HashSet<AITravelRules.Cell> _unk = new HashSet<AITravelRules.Cell>();
        public Canvas Carve(int x, int y)
        {
            _m[new AITravelRules.Cell(x, y)] = true;
            for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) { var c = new AITravelRules.Cell(x + dx, y + dy); if (!_m.ContainsKey(c)) _m[c] = false; }
            return this;
        }
        public Canvas Room(int x0, int y0, int w, int h) { for (int x = x0; x < x0 + w; x++) for (int y = y0; y < y0 + h; y++) Carve(x, y); return this; }
        public Canvas Line(int x0, int y0, int x1, int y1) { for (int x = Math.Min(x0, x1); x <= Math.Max(x0, x1); x++) for (int y = Math.Min(y0, y1); y <= Math.Max(y0, y1); y++) Carve(x, y); return this; }
        public Canvas Wall(int x, int y) { _m[new AITravelRules.Cell(x, y)] = false; return this; }
        public Canvas Block(int x0, int y0, int w, int h) { for (int x = x0; x < x0 + w; x++) for (int y = y0; y < y0 + h; y++) Wall(x, y); return this; }
        public Canvas Unseen(int x, int y) { _unk.Add(new AITravelRules.Cell(x, y)); return this; }
        public bool? At(AITravelRules.Cell c) => _unk.Contains(c) ? (bool?)null : _m.TryGetValue(c, out bool v) ? v : (bool?)null;
        public ObservedGrid Grid() { var g = new ObservedGrid(); foreach (var kv in _m) if (!_unk.Contains(kv.Key)) g.Set(kv.Key, kv.Value); return g; }
    }
    static AITravelRules.Cell C(int x, int y) => new AITravelRules.Cell(x, y);

    // every value of an analysis, as text: two analyses are the same when this is
    public static string Sig(AIAreaRules.Map m)
    {
        var sb = new StringBuilder();
        sb.Append("cells ").Append(m.Cells).Append(" origin ").Append(m.Ox).Append(',').Append(m.Oy).Append(' ').Append(m.W).Append('\n');
        foreach (var a in m.Areas)
        {
            sb.Append($"A{a.Index} n{a.Count} c{a.Centre.X},{a.Centre.Y} j{(a.Junction ? 1 : 0)} owner{(a.Owner == m ? 1 : 0)}");
            foreach (var e in a.Exits)
            {
                sb.Append($" [{e.Kind} g{e.Gate.X},{e.Gate.Y}>{e.GateOut} s{e.Sector} to{e.ToArea} u{(e.Unexplored ? 1 : 0)} d{(e.DeadEnd ? 1 : 0)} l{(e.Loop ? 1 : 0)} c{e.Connector} m");
                for (int i = 0; i < e.Mouth.Count; i++) sb.Append($"{e.Mouth[i].X},{e.Mouth[i].Y}>{e.MouthOut[i]};");
                sb.Append(']');
            }
            sb.Append('\n');
        }
        foreach (var c in m.Connectors)
        {
            var cells = new List<AITravelRules.Cell>(c.Cells); cells.Sort((x, y) => x.Y != y.Y ? x.Y.CompareTo(y.Y) : x.X.CompareTo(y.X));
            var areas = new List<int>(c.Areas);   // in the set's own order: the first other area is an exit's ToArea
            sb.Append($"K{c.Index} areas {string.Join(",", areas)} cells");
            foreach (var x in cells) sb.Append($" {x.X},{x.Y}");
            sb.Append(" open"); foreach (var o in c.Openings) sb.Append($" {o.Inside.X},{o.Inside.Y}>{o.Outside.X},{o.Outside.Y}:{o.Area}");
            sb.Append(" edge"); foreach (var x in c.Edge) sb.Append($" {x.X},{x.Y}");
            sb.Append('\n');
        }
        if (m.AreaGrid != null) sb.Append("ag ").Append(string.Join(",", m.AreaGrid)).Append('\n');
        if (m.ConnectorGrid != null) sb.Append("kg ").Append(string.Join(",", m.ConnectorGrid)).Append('\n');
        if (m.CoreGrid != null) { sb.Append("cg "); foreach (bool b in m.CoreGrid) sb.Append(b ? '1' : '0'); sb.Append('\n'); }
        return sb.ToString();
    }
    static int Rooms(AIAreaRules.Map m) { int n = 0; foreach (var a in m.Areas) if (!a.Junction) n++; return n; }
    static int Junctions(AIAreaRules.Map m) { int n = 0; foreach (var a in m.Areas) if (a.Junction) n++; return n; }
    static string Sizes(AIAreaRules.Map m)
    {
        var l = new List<int>(); foreach (var a in m.Areas) if (!a.Junction) l.Add(a.Count); l.Sort((x, y) => y.CompareTo(x));
        return l.Count == 0 ? "-" : string.Join(".", l);
    }
    static string Shape(AIAreaRules.Map m) => $"rooms {Rooms(m)} ({Sizes(m)}), junctions {Junctions(m)}, connectors {m.Connectors.Count}";
    const int Isl = AIAreaRules.IslandMaxCells, Join = AIAreaRules.RoomJoinCells;

    static readonly List<(string name, Canvas map, AITravelRules.Cell at, int radius)> Hand = new List<(string, Canvas, AITravelRules.Cell, int)>();
    static Canvas Keep(string name, Canvas c, int ax = 1, int ay = 1, int radius = AIAreaRules.WindowRadius) { Hand.Add((name, c, C(ax, ay), radius)); return c; }

    public static void Run()
    {
        Hand.Clear();
        Program.Check(AIAreaRules.IslandMaxCells == 9 && AIAreaRules.RoomJoinCells == 300, $"ROOM 0: the room model's numbers are the decided ones (island {AIAreaRules.IslandMaxCells}, join {AIAreaRules.RoomJoinCells})");

        // 1. a walled 12x10 room with a blocked cell and a 2x2 blocked group in the middle: one room
        var m1 = Keep("1 objects", new Canvas().Room(0, 0, 12, 10).Wall(3, 4).Block(7, 4, 2, 2));
        var on1 = AIAreaRules.Analyze(C(1, 1), m1.At); var off1 = AIAreaRules.Analyze(C(1, 1), m1.At, roomModel: false); var b1 = AIAreaRules.AnalyzeWith(C(1, 1), m1.At, Isl, 0);
        Program.Check(on1.Areas.Count == 1 && !on1.Areas[0].Junction && on1.Connectors.Count == 0 && on1.Areas[0].Count == 115,
            $"ROOM 1: a 12x10 room with a blocked cell and a 2x2 group in it is one room of 115 cells — {Shape(on1)}; without the room model {Shape(off1)}");
        Program.Check(Sig(b1) == Sig(on1) && Sig(off1) != Sig(on1), $"ROOM 1b: the islands alone do it (no join needed), and the analysis without the room model reads that room differently — islands only {Shape(b1)}");
        Program.Check(on1.AreaIndex(C(3, 4)) == -1 && on1.AreaIndex(C(7, 5)) == -1 && on1.ConnectorIndex(C(3, 4)) == -1 && !on1.CoreAt(C(3, 4)) && on1.Cells == 115,
            "ROOM 1c: an island cell stays blocked everywhere else — no room cell, no connector cell, no core, not counted");
        Program.Check(on1.CoreAt(C(4, 4)) && !off1.CoreAt(C(4, 4)), "ROOM 1d: the cell beside the object is a core cell with the room model (clearance past the island) and was none without");

        // 2. the same room with one blocked group of 10 cells (over the limit): as the analysis was
        var m2 = Keep("2 group of 10", new Canvas().Room(0, 0, 12, 10).Block(5, 2, 2, 5));
        var m2b = new Canvas().Room(0, 0, 12, 10).Block(5, 3, 3, 3);
        Program.Check(Sig(AIAreaRules.AnalyzeWith(C(1, 1), m2.At, Isl, 0)) == Sig(AIAreaRules.AnalyzeWith(C(1, 1), m2.At, 0, 0)),
            $"ROOM 2: a blocked group of 10 cells is no island — the analysis is the one without islands ({Shape(AIAreaRules.AnalyzeWith(C(1, 1), m2.At, Isl, 0))})");
        Program.Check(Sig(AIAreaRules.AnalyzeWith(C(1, 1), m2b.At, Isl, 0)) != Sig(AIAreaRules.AnalyzeWith(C(1, 1), m2b.At, 0, 0)),
            "ROOM 2b: a group of 9 cells (3x3) is an island — the limit is 'at most 9'");

        // 3. no island: part of the wall (also over a corner), beside a cell not seen (also over a corner), on the window edge
        var m3a = Keep("3 on the wall", new Canvas().Room(0, 0, 12, 10).Wall(0, 0).Wall(1, 1), 5, 5);
        var m3a2 = new Canvas().Room(0, 0, 12, 10).Wall(1, 1);
        Program.Check(Sig(AIAreaRules.AnalyzeWith(C(5, 5), m3a.At, Isl, 0)) == Sig(AIAreaRules.AnalyzeWith(C(5, 5), m3a.At, 0, 0)) && Sig(AIAreaRules.AnalyzeWith(C(5, 5), m3a2.At, Isl, 0)) != Sig(AIAreaRules.AnalyzeWith(C(5, 5), m3a2.At, 0, 0)),
            "ROOM 3a: a blocked cell joined to the wall over a corner is part of the wall, no island (the same cell standing free is one)");
        var m3b = Keep("3 beside unseen", new Canvas().Room(0, 0, 12, 10).Wall(5, 5).Unseen(6, 5));
        var m3b2 = Keep("3 unseen over a corner", new Canvas().Room(0, 0, 12, 10).Wall(5, 5).Unseen(6, 6));
        var m3b3 = new Canvas().Room(0, 0, 12, 10).Wall(5, 5);
        Program.Check(Sig(AIAreaRules.AnalyzeWith(C(1, 1), m3b.At, Isl, 0)) == Sig(AIAreaRules.AnalyzeWith(C(1, 1), m3b.At, 0, 0)) && Sig(AIAreaRules.AnalyzeWith(C(1, 1), m3b2.At, Isl, 0)) == Sig(AIAreaRules.AnalyzeWith(C(1, 1), m3b2.At, 0, 0))
            && Sig(AIAreaRules.AnalyzeWith(C(1, 1), m3b3.At, Isl, 0)) != Sig(AIAreaRules.AnalyzeWith(C(1, 1), m3b3.At, 0, 0)),
            "ROOM 3b: a blocked cell beside a cell not seen (straight or over a corner) is no island (with every cell around it seen it is one)");
        var m3c = Keep("3 window edge", new Canvas().Room(-10, -10, 21, 21).Wall(6, 0), 0, 0, 6);
        var m3c2 = new Canvas().Room(-10, -10, 21, 21).Wall(5, 0);
        Program.Check(Sig(AIAreaRules.AnalyzeWith(C(0, 0), m3c.At, Isl, 0, 6)) == Sig(AIAreaRules.AnalyzeWith(C(0, 0), m3c.At, 0, 0, 6)) && Sig(AIAreaRules.AnalyzeWith(C(0, 0), m3c2.At, Isl, 0, 6)) != Sig(AIAreaRules.AnalyzeWith(C(0, 0), m3c2.At, 0, 0, 6)),
            "ROOM 3c: a blocked cell on the window edge is no island (one cell further in it is one)");

        // 4. rooms of 60 and 50 cells touching through a gap one cell wide, and two cells wide: one room
        foreach (int wide in new[] { 1, 2 })
        {
            var m4 = Keep($"4 60+50, gap {wide}", new Canvas().Room(0, 0, 10, 6).Room(0, 7, 10, 5).Line(4, 6, 3 + wide, 6));
            var on = AIAreaRules.Analyze(C(1, 1), m4.At); var off = AIAreaRules.Analyze(C(1, 1), m4.At, roomModel: false);
            Program.Check(on.Areas.Count == 1 && on.Areas[0].Count == 110 + wide && on.Connectors.Count == 0 && Rooms(off) == 2 && off.Connectors.Count == 0 && on.AreaAt(C(1, 1)) == on.AreaAt(C(1, 8)),
                $"ROOM 4 (gap {wide}): rooms of 60 and 50 cells in contact are one room of {110 + wide} — {Shape(on)}; without the room model {Shape(off)}");
        }

        // 5. rooms of 250 and 100 cells touching: two rooms (350 > 300), nothing changed
        var m5 = Keep("5 250+100", new Canvas().Room(0, 0, 25, 10).Room(0, 11, 10, 10).Carve(4, 10));
        var on5 = AIAreaRules.Analyze(C(1, 1), m5.At); var off5 = AIAreaRules.Analyze(C(1, 1), m5.At, roomModel: false);
        Program.Check(Rooms(on5) == 2 && on5.AreaAt(C(1, 1)) != on5.AreaAt(C(1, 12)) && Sig(on5) == Sig(off5), $"ROOM 5: rooms of 250 and 100 cells in contact stay two rooms, the analysis unchanged — {Shape(on5)}");

        // 6. three rooms in a row, 40 - 50 - 260: only 40 + 50 join (the smallest pair first; 90 + 260 is over)
        var m6 = Keep("6 40-50-260", new Canvas().Room(0, 0, 8, 5).Room(9, 0, 10, 5).Room(20, 0, 26, 10).Carve(8, 2).Carve(19, 2));
        var on6 = AIAreaRules.Analyze(C(1, 1), m6.At); var off6 = AIAreaRules.Analyze(C(1, 1), m6.At, roomModel: false);
        Program.Check(Rooms(off6) == 3 && Rooms(on6) == 2 && on6.AreaAt(C(1, 1)) == on6.AreaAt(C(10, 1)) && on6.AreaAt(C(21, 1)) != on6.AreaAt(C(1, 1)) && on6.AreaAt(C(1, 1)).Count + on6.AreaAt(C(21, 1)).Count == 352,
            $"ROOM 6: of three rooms 40 - 50 - 260 only the two small ones are one room — {Shape(on6)}; without the room model {Shape(off6)}");
        // 6b. 40 - 200 - 90: both pairs fit (241 and 291) but not all three — the smaller pair is the one joined
        var m6b = Keep("6b 40-200-90", new Canvas().Room(0, 0, 8, 5).Room(9, 0, 20, 10).Room(30, 0, 9, 10).Carve(8, 2).Carve(29, 2));
        var on6b = AIAreaRules.Analyze(C(1, 1), m6b.At);
        Program.Check(Rooms(on6b) == 2 && on6b.AreaAt(C(1, 1)) == on6b.AreaAt(C(10, 1)) && on6b.AreaAt(C(31, 1)) != on6b.AreaAt(C(1, 1)),
            $"ROOM 6b: 40 - 200 - 90, both pairs under the limit and all three over it: the pair with the fewer cells (40 + 200) is the room — {Shape(on6b)}");
        // 6c. the limit is 'at most', counted without the gap cell (검수 3 반영: the boundary cells are not counted — which
        // room the gap cell belongs to follows the character's cell): 150 + 150 joins (a room of 301 cells with the gap
        // cell), 150 + 151 does not
        var m6c = new Canvas().Room(0, 0, 15, 10).Room(0, 11, 15, 10).Carve(4, 10);
        var m6d = new Canvas().Room(0, 0, 15, 10).Room(0, 11, 15, 10).Carve(4, 10).Carve(15, 15);
        Program.Check(Rooms(AIAreaRules.Analyze(C(1, 1), m6c.At)) == 1 && AIAreaRules.Analyze(C(1, 1), m6c.At).Areas[0].Count == 301 && Rooms(AIAreaRules.Analyze(C(1, 1), m6d.At)) == 2,
            $"ROOM 6c: two rooms of 150 + 150 cells (the gap cell not counted) are one room, of 150 + 151 two — {Shape(AIAreaRules.Analyze(C(1, 1), m6c.At))} / {Shape(AIAreaRules.Analyze(C(1, 1), m6d.At))}");

        // 7. room - corridor junction - room (the junction's third arm runs on to cells not seen): the junction stays, the rooms do not touch
        var m7 = Keep("7 junction", new Canvas().Room(0, 0, 7, 7).Room(16, 0, 7, 7).Line(7, 3, 15, 3).Line(11, 4, 11, 10).Unseen(11, 11));
        var on7 = AIAreaRules.Analyze(C(1, 1), m7.At); var off7 = AIAreaRules.Analyze(C(1, 1), m7.At, roomModel: false);
        var j7 = on7.AreaAt(C(11, 3));
        Program.Check(Rooms(on7) == 2 && Junctions(on7) == 1 && j7 != null && j7.Junction && on7.AreaAt(C(1, 1)) != on7.AreaAt(C(17, 1)) && Sig(on7) == Sig(off7),
            $"ROOM 7: room - junction - room: the junction is left as it is and the two rooms (98 cells together, not in contact) are not joined — {Shape(on7)}");
        // 7b. a junction directly beside a room is not joined to it either (rooms only)
        var m7b = Keep("7b junction beside a room", new Canvas().Room(0, 0, 7, 7).Carve(7, 3).Line(8, 0, 8, 6).Unseen(8, -1).Unseen(8, 7));
        var on7b = AIAreaRules.Analyze(C(1, 1), m7b.At); var off7b = AIAreaRules.Analyze(C(1, 1), m7b.At, roomModel: false);
        Program.Check(Sig(on7b) == Sig(off7b), $"ROOM 7b: whatever a corridor crossing beside a room is read as, the room model does not change it — {Shape(on7b)}");

        // 8. a corridor from the joined room back into it; a third room between the two by index (the indexes are made gapless)
        var m8 = Keep("8 loop", new Canvas().Room(0, 0, 8, 6).Room(0, 7, 8, 6).Room(30, 0, 17, 18).Carve(3, 6)
            .Line(-5, 2, -1, 2).Line(-5, 3, -5, 10).Line(-4, 10, -1, 10).Line(8, 3, 29, 3));
        var on8 = AIAreaRules.Analyze(C(1, 1), m8.At); var off8 = AIAreaRules.Analyze(C(1, 1), m8.At, roomModel: false);
        var room8 = on8.AreaAt(C(1, 1)); var far8 = on8.AreaAt(C(31, 1)); var loop8 = on8.ConnectorAt(C(-5, 5)); var way8 = on8.ConnectorAt(C(20, 3));
        bool shape8 = on8.Areas.Count == 2 && room8 != null && room8 == on8.AreaAt(C(1, 8)) && room8.Index == 0 && room8.Count == 100 && far8 != null && far8.Index == 1 && far8.Count == 307 && loop8 != null && way8 != null
            && off8.Areas.Count == 3 && off8.AreaAt(C(1, 1)).Index == 0 && off8.AreaAt(C(31, 1)).Index == 1 && off8.AreaAt(C(1, 8)).Index == 2;
        Program.Check(shape8, $"ROOM 8: the two small rooms (indexes 0 and 2 without the room model) are room 0 of 100 cells (48 + 48, the gap and the three corridor mouths) and the large room between them by index stays 1 — {Shape(on8)}; without {Shape(off8)}");
        if (shape8)
        {
            bool idx = true; for (int i = 0; i < on8.Areas.Count; i++) idx &= on8.Areas[i].Index == i && on8.Areas[i].Owner == on8;
            var loops = room8.Exits.FindAll(e => e.Kind == AIAreaRules.ExitKind.Connector && e.Connector == loop8.Index);
            Program.Check(idx && loops.Count == 2 && loops.TrueForAll(e => e.Loop && !e.DeadEnd && e.ToArea == -1 && !e.Unexplored),
                $"ROOM 8b: the corridor with both ends on the joined room is two 'comes back into this room' exits ({loops.Count}: {string.Join(" ", loops.ConvertAll(e => $"{e.Gate.X},{e.Gate.Y} loop {e.Loop}"))})");
            Program.Check(loop8.Areas.Count == 1 && loop8.Areas.Contains(0) && loop8.Openings.Count == 2 && loop8.Openings.TrueForAll(o => o.Area == 0 && on8.AreaIndex(o.Outside) == 0),
                $"ROOM 8c: that corridor's rooms and openings carry the new index (areas {string.Join(",", loop8.Areas)}; openings {string.Join(" ", loop8.Openings.ConvertAll(o => o.Area.ToString()))})");
            var out8 = room8.Exits.Find(e => e.Kind == AIAreaRules.ExitKind.Connector && e.Connector == way8.Index);
            Program.Check(way8.Areas.Count == 2 && way8.Areas.Contains(0) && way8.Areas.Contains(1) && way8.Openings.TrueForAll(o => o.Area == on8.AreaIndex(o.Outside)) && out8 != null && out8.ToArea == 1 && !out8.Loop
                && far8.Exits.Exists(e => e.Kind == AIAreaRules.ExitKind.Connector && e.ToArea == 0),
                "ROOM 8d: the corridor to the third room leads from room 0 to room 1 and back, its openings by the new indexes");
            Program.Check(!room8.Exits.Exists(e => e.Kind == AIAreaRules.ExitKind.Contact) && on8.CoreAt(C(3, 3)) && on8.CoreAt(C(3, 9)) && room8.IsCore(room8.Centre),
                $"ROOM 8e: no contact exit is left inside the joined room; the cores of both parts are its cores and its centre is one of them ({room8.Centre.X},{room8.Centre.Y})");
            var tracker = new AreaTracker(); var ids = tracker.Assign(off8); int idA = ids[0], idB = ids[2]; var ids2 = tracker.Assign(on8);
            Program.Check(ids2[0] == Math.Min(idA, idB) && ids2[1] == ids[1], $"ROOM 8f: the joined room keeps the older id of its parts ({idA}, {idB} -> {ids2[0]}), the other room its own");
        }

        // 11. the two 11x11 rooms of TCE (ContactEntranceTests: 121 + 121 cells, a one-cell gap) are one room with the room
        // model: that check is about two areas in contact, so it runs the analysis without the room model
        Canvas m11 = new Canvas(); for (int x = -14; x <= 12; x++) for (int y = -7; y <= 7; y++) { if (y < -5 || y > 5) m11.Wall(x, y); else if (x >= -12 && x <= -2 || x >= 0 && x <= 10 || x == -1 && y == 0) m11.Carve(x, y); else m11.Wall(x, y); }
        Keep("11 TCE rooms", m11, -7, 0);
        var on11 = AIAreaRules.Analyze(C(-7, 0), m11.At); var off11 = AIAreaRules.Analyze(C(-7, 0), m11.At, roomModel: false);
        Program.Check(on11.Areas.Count == 1 && on11.Areas[0].Count == 243 && Rooms(off11) == 2, $"ROOM 11: the two rooms of the TCE check are one room of 243 cells with the room model — {Shape(on11)}; without {Shape(off11)}");

        // 9. the room model off (no roommodel.on): the analysis as it was (the copy of AIAreaRules.Analyze before this change), value for value —
        // every hand map above, and random caves through both entries (the cell function and the block grid)
        int same = 0, total = 0, differ = 0; string firstBad = null; int sound = 0; string firstUnsound = null;
        void Off(string name, Func<AITravelRules.Cell, bool?> state, ObservedGrid grid, AITravelRules.Cell at, int radius)
        {
            string old = Sig(PreRoomAnalyze.Analyze(at, state, radius));
            string a = Sig(AIAreaRules.Analyze(at, state, radius, false)), b = Sig(AIAreaRules.AnalyzeWith(at, state, 0, 0, radius)), c = Sig(AIAreaRules.Analyze(at, grid, radius, false));
            total++; if (a == old && b == old && c == old) same++; else if (firstBad == null) firstBad = name;
            var on = AIAreaRules.Analyze(at, grid, radius);
            if (Sig(on) != old) differ++;
            string bad = Unsound(on) ?? Unsound(AIAreaRules.Analyze(at, state, radius)); if (bad == null) sound++; else if (firstUnsound == null) firstUnsound = name + ": " + bad;   // 검수 3 반영 1
        }
        foreach (var h in Hand) Off(h.name, h.map.At, h.map.Grid(), h.at, h.radius);
        int hand = total, handSame = same, handDiffer = differ;
        Program.Check(handSame == hand, $"ROOM 9: with the room model off every hand map reads as the analysis before it did, value for value ({handSame} of {hand}{(firstBad == null ? "" : ", first difference: " + firstBad)}); the room model changes {handDiffer} of them");
        var rng = new Random(20261113);
        for (int k = 0; k < 60; k++)
        {
            var cave = Cave(rng, 30 + k % 3 * 9, 0.52 + k % 5 * 0.04);
            Off("cave " + k, cave.At, cave.Grid(), C(0, 0), k % 4 == 0 ? 20 : AIAreaRules.WindowRadius);
        }
        Program.Check(same == total && differ - handDiffer >= 10, $"ROOM 9b: the same on {total - hand} random caves, through the cell function and the block grid ({same - handSame} the same{(firstBad == null ? "" : ", first difference: " + firstBad)}); the room model changes {differ - handDiffer} of them");
        Program.Check(sound == total, $"ROOM 12: every analysis with the room model holds together — the indexes are the positions, every cell's room and connector exist, the counts, openings and exits agree with the cell grid ({sound} of {total} hand maps and caves{(firstUnsound == null ? "" : "; first: " + firstUnsound)})");
        Review3();

        // 10. the C# analysis against the JS port the room model was measured with (room-measure/lib.js): the 07:19 base
        // at 215 / 400 / 565 s, analysed from (5,2) — one room of 111 / 117 / 111 cells; the values of the other steps too
        var want = new (string file, string off, string island, string on)[]
        {
            ("base0719-t215", "rooms 3 (38.26.14), junctions 2, connectors 5", "rooms 3 (46.39.26), junctions 0, connectors 3", "rooms 1 (111), junctions 0, connectors 3"),
            ("base0719-t400", "rooms 4 (38.24.20.10), junctions 1, connectors 4", "rooms 3 (47.46.24), junctions 0, connectors 1", "rooms 1 (117), junctions 0, connectors 1"),
            ("base0719-t565", "rooms 4 (38.24.20.10), junctions 2, connectors 5", "rooms 3 (46.41.24), junctions 0, connectors 2", "rooms 1 (111), junctions 0, connectors 2"),
        };
        foreach (var w in want)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "room", w.file + ".txt");
            if (!File.Exists(path)) { Program.Check(false, $"ROOM 10 {w.file}: fixture missing ({path})"); continue; }
            var win = ReadWindow(path);
            string off = Shape(AIAreaRules.Analyze(win.at, win.state, roomModel: false)), isl = Shape(AIAreaRules.AnalyzeWith(win.at, win.state, Isl, 0)), on = Shape(AIAreaRules.Analyze(win.at, win.state));
            string on150 = Shape(AIAreaRules.AnalyzeWith(win.at, win.state, Isl, 150)), on100 = Shape(AIAreaRules.AnalyzeWith(win.at, win.state, Isl, 100));
            Program.Check(off == w.off && isl == w.island && on == w.on && on150 == w.on && on100.StartsWith("rooms 2 "),
                $"ROOM 10 {w.file}: as the JS port measured — without the room model [{off}], islands only [{isl}], the room model [{on}] (limit 150 the same, limit 100 [{on100}])");
        }
    }

    // a random cave: noise smoothed twice inside a ragged disc, not seen outside it; (0,0) and the cells around it walkable
    static Canvas Cave(Random rng, int r, double open)
    {
        int n = 2 * r + 1; var g = new bool[n, n];
        for (int x = 0; x < n; x++) for (int y = 0; y < n; y++) g[x, y] = rng.NextDouble() < open;
        for (int pass = 0; pass < 2; pass++)
        {
            var h = new bool[n, n];
            for (int x = 0; x < n; x++) for (int y = 0; y < n; y++)
            {
                int c = 0; for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) { int xx = x + dx, yy = y + dy; if (xx >= 0 && yy >= 0 && xx < n && yy < n && g[xx, yy]) c++; }
                h[x, y] = c >= 5;
            }
            g = h;
        }
        var cv = new Canvas();
        for (int x = 0; x < n; x++) for (int y = 0; y < n; y++)
        {
            int wx = x - r, wy = y - r; double d = Math.Sqrt(wx * wx + wy * wy);
            if (d > r - 2 + rng.Next(3)) continue;   // not seen
            if (g[x, y] || Math.Abs(wx) + Math.Abs(wy) <= 1) cv.Carve(wx, wy); else cv.Wall(wx, wy);
        }
        // Carve walls the cells around a walkable one that were not set: take those back where the cell is outside the disc
        for (int x = -r - 2; x <= r + 2; x++) for (int y = -r - 2; y <= r + 2; y++) if (Math.Sqrt(x * x + y * y) > r + 1) cv.Unseen(x, y);
        return cv;
    }

    // ---- windows as text. A fixture (cut to the seen cells): line 1 "cx cy x0 y0", then rows of '.', '#', '?' from y0 up.
    // A whole window of room-windows.mjs: line 1 "cx cy", then 97 rows of 97 from cy - 48 up.
    static (AITravelRules.Cell at, Func<AITravelRules.Cell, bool?> state, ObservedGrid grid) ReadWindow(string path)
    {
        var lines = File.ReadAllLines(path); var head = lines[0].Split(' ');
        int cx = int.Parse(head[0]), cy = int.Parse(head[1]);
        int x0 = head.Length > 2 ? int.Parse(head[2]) : cx - AIAreaRules.WindowRadius, y0 = head.Length > 3 ? int.Parse(head[3]) : cy - AIAreaRules.WindowRadius;
        var cells = new Dictionary<AITravelRules.Cell, bool>(); var grid = new ObservedGrid();
        for (int r = 1; r < lines.Length; r++) for (int i = 0; i < lines[r].Length; i++)
        {
            char ch = lines[r][i]; if (ch != '.' && ch != '#') continue;
            var c = new AITravelRules.Cell(x0 + i, y0 + r - 1); cells[c] = ch == '.'; grid.Set(c, ch == '.');
        }
        return (new AITravelRules.Cell(cx, cy), c => cells.TryGetValue(c, out bool v) ? v : (bool?)null, grid);
    }
}
