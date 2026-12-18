// BASEAREAGROW: the base range grown at once over tiles dug next to it (Core/AIBaseAreaGrow.cs, the marks Core/AIBaseAreaGrowMarks.cs) —
// a piece of tiles closed when judged and open now (with the judged map's small open places) goes in when it touches the range, reaches
// no other zone, gap or neck open now and is 1024 tiles at most; doors (then and now), '?' (then and now), the window's end and the
// enclosure stop it. The dug tiles (AreaInput.pinned) stay in the range and count out of the size rules (AreaZone.OwnArea: wide, the
// core room, the host pins' majority); the wider window is still asked by every tile. The map file and hash carry pinned only when
// there are some. The game side (AIBaseArea.GrowFrame, the tile hit watch, MineSkill's mark) from the sources.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class BaseAreaGrowTests
{
    public static void Run() { Tunnel(); Other(); Doors(); Enclosure(); Alone(); Big(); Unseen(); Skip(); Unusable(); Small(); Marks(); Watch(); Size(); EdgeWindow(); NoPins(); HostPins(); MapFile(); DoorSize(); DoorOnRange(); Sources(); }

    static void Check(bool ok, string what) => Program.Check(ok, "BASEAREAGROW " + what);
    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static AreaMap V3(AreaInput a) => AIBaseAreaMap.Build(a, AIBaseAreaMap.MapVer);
    static List<(int x, int y)> Box(int x0, int y0, int x1, int y1) { var l = new List<(int x, int y)>(); for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) l.Add((x, y)); return l; }
    static string L(IEnumerable<(int x, int y)> l) => string.Join(" ", l.Select(t => $"({t.x},{t.y})"));

    // the core room ±5 round the base point (0,0), natural walls round it (no trace: the enclosure is the square of 16)
    static AreaInput Room(int r = 30) { var a = AreaInput.Blank("grow", 0, 0, r, '#'); Fill(a, -5, -5, 5, 5, '.'); return a; }
    static AreaInput Dug(AreaInput a, params (int x0, int y0, int x1, int y1)[] boxes) { foreach (var b in boxes) Fill(a, b.x0, b.y0, b.x1, b.y1, '.'); return a; }
    // the live codes: the input now ('\0' outside it: not open), the doors 'D'
    static Func<int, int, char> Live(AreaInput now, HashSet<(int x, int y)> doors = null) => (x, y) => doors != null && doors.Contains((x, y)) ? 'D' : now.At(x, y);
    static AreaRange CoreRange(AreaMap m) => AIBaseAreaRules.Range(m, new[] { m.Base.id });
    static GrowResult Grow(AreaInput judged, AreaInput now, IEnumerable<(int x, int y)> marks, HashSet<(int x, int y)> doors = null, Func<int, int, bool> skip = null, int max = AIBaseAreaGrow.MaxTiles)
    {
        var m = V3(judged);
        return AIBaseAreaGrow.Count(CoreRange(m), m, marks, Live(now, doors), skip, max);
    }
    static bool Same(List<(int x, int y)> got, IEnumerable<(int x, int y)> want) { var w = new HashSet<(int x, int y)>(want); return got.Count == w.Count && got.All(w.Contains); }

    // 1: a 1×3 tunnel dug from the core room
    static void Tunnel()
    {
        var res = Grow(Room(), Dug(Room(), (6, 0, 8, 0)), new[] { (8, 0) });
        Check(Same(res.Add, Box(6, 0, 8, 0)) && res.Rejected.Count == 0 && res.Seeds == 1 && res.Pieces == 1,
            $"1 a 1×3 tunnel out of the core room: its 3 tiles put in — [{L(res.Add)}] {string.Join(" / ", res.Rejected)}");
    }

    // 2: the tunnel reaches room B (a zone, open now) — not put in; 2b: B walled up now — put in
    static void Other()
    {
        var judged = Room(); Fill(judged, 12, -1, 14, 1, '.');
        var m = V3(judged);
        if (m.ZoneAt(13, 0) == null || m.ZoneAt(13, 0) == m.Base) { Check(false, "2 harness: room B not a zone of its own"); return; }
        var now = Dug(Room(), (6, 0, 11, 0)); Fill(now, 12, -1, 14, 1, '.');
        var res = Grow(judged, now, new[] { (11, 0) });
        var shut = Dug(Room(), (6, 0, 11, 0));   // B filled with walls now
        var res2 = Grow(judged, shut, new[] { (11, 0) });
        Check(res.Add.Count == 0 && res.Rejected.Count == 1 && res.Rejected[0].Contains("another place " + m.ZoneAt(13, 0).id) && Same(res2.Add, Box(6, 0, 11, 0)),
            $"2 a tunnel that reaches another zone open now is not put in ({string.Join(" / ", res.Rejected)}); 2b the zone walled up now: the tunnel put in ({res2.Add.Count})");
    }

    // 3: a door of the judged map stops it; 3b a door hung since (live 'D'); 3c a door of the judged map taken away since
    static void Doors()
    {
        var judgedD = Room(); judgedD.Set(9, 0, 'D');
        var nowD = Dug(Room(), (6, 0, 8, 0), (10, 0, 12, 0)); nowD.Set(9, 0, 'D');
        var r3 = Grow(judgedD, nowD, new[] { (8, 0), (12, 0) });
        var r3b = Grow(Room(), Dug(Room(), (6, 0, 12, 0)), new[] { (6, 0), (12, 0) }, new HashSet<(int x, int y)> { (9, 0) });
        var r3c = Grow(judgedD, Dug(Room(), (6, 0, 12, 0)), new[] { (6, 0), (12, 0) });
        Check(Same(r3.Add, Box(6, 0, 8, 0)) && r3.Rejected.Count == 1 && r3.Rejected[0].Contains("not next to the range")
              && Same(r3b.Add, Box(6, 0, 8, 0)) && r3b.Rejected.Count == 1 && Same(r3c.Add, Box(6, 0, 8, 0)) && r3c.Rejected.Count == 1,
            $"3 the judged door stops it, the room past it not put in; 3b a door hung since stops it; 3c a judged door taken away since still stops it — [{L(r3.Add)}] [{L(r3b.Add)}] [{L(r3c.Add)}]");
    }

    // 4: dug out past the enclosure (the square of 16) — the part inside it only, ring counted; 4b: past the judged window's end
    static void Enclosure()
    {
        var res = Grow(Room(), Dug(Room(), (6, 0, 28, 0)), new[] { (6, 0) });
        var small = Room(12);                         // the window ±12 (the enclosure clamped to it)
        var res2 = Grow(small, Dug(Room(20), (6, 0, 18, 0)), new[] { (6, 0) });
        Check(Same(res.Add, Box(6, 0, 16, 0)) && res.Ring > 0 && Same(res2.Add, Box(6, 0, 12, 0)) && res2.Ring == 0,
            $"4 a tunnel out past the enclosure: the tiles inside it put in, the outside open now counted as ring ({res.Add.Count}, ring {res.Ring}); 4b past the window's end: the window's part ({res2.Add.Count})");
    }

    // 5: a hole dug that does not touch the range
    static void Alone()
    {
        var res = Grow(Room(), Dug(Room(), (8, 0, 9, 0)), new[] { (9, 0) });
        Check(res.Add.Count == 0 && res.Rejected.Count == 1 && res.Rejected[0].Contains("not next to the range"), $"5 a hole not next to the range is not put in — {string.Join(" / ", res.Rejected)}");
    }

    // 6: a piece bigger than the bar
    static void Big()
    {
        var now = Dug(Room(), (6, -5, 16, 5));
        var res = Grow(Room(), now, new[] { (6, 0) }, max: 100);
        var all = Grow(Room(), now, new[] { (6, 0) });
        Check(AIBaseAreaGrow.MaxTiles == 1024 && res.Add.Count == 0 && res.Rejected.Count == 1 && res.Rejected[0].Contains("over 100") && all.Add.Count == 121,
            $"6 a piece over the bar (1024; 100 here) is not put in ({string.Join(" / ", res.Rejected)}); under it, its 121 tiles are");
    }

    // 7: '?' now stops it; 7b: '?' when judged stops it
    static void Unseen()
    {
        // marks: (7,0) '?' now and (9,0) a wall now — both handed back (Closed), in the order marked
        var now = Dug(Room(), (6, 0, 8, 0)); now.Set(7, 0, '?');
        var res = Grow(Room(), now, new[] { (6, 0), (7, 0), (8, 0), (9, 0) });
        var judged = Room(); judged.Set(7, 0, '?');
        var res2 = Grow(judged, Dug(Room(), (6, 0, 8, 0)), new[] { (6, 0), (8, 0) });
        Check(Same(res.Add, new[] { (6, 0) }) && res.Closed.SequenceEqual(new (int x, int y)[] { (7, 0), (9, 0) }) && res.Rejected.Count == 1
              && Same(res2.Add, new[] { (6, 0) }) && res2.Rejected.Count == 1 && res2.Closed.Count == 0,
            $"7 a tile not seen now stops it ([{L(res.Add)}]) and its mark is handed back with the wall's ([{L(res.Closed)}]); 7b a tile not seen when judged (open now) stops it, no mark back ([{L(res2.Add)}], [{L(res2.Closed)}])");
    }

    // 8: a skipped tile (a drop pin, a dropped zone, an open dig job) is never taken
    static void Skip()
    {
        var judged = Room(); var m = V3(judged);
        var drop = new AreaPins(); drop.PinZone(new[] { (7, 0) }, false, "호스트", 1);
        var dropped = AIBaseAreaRules.Dropped(m, drop);
        var res = AIBaseAreaGrow.Count(CoreRange(m), m, new[] { (6, 0), (8, 0) }, Live(Dug(Room(), (6, 0, 8, 0))), dropped);
        var digs = new HashSet<(int x, int y)> { (7, 0) };
        var res2 = AIBaseAreaGrow.Count(CoreRange(m), m, new[] { (6, 0), (8, 0) }, Live(Dug(Room(), (6, 0, 8, 0))), (x, y) => digs.Contains((x, y)));
        Check(Same(res.Add, new[] { (6, 0) }) && Same(res2.Add, new[] { (6, 0) }),
            $"8 a drop tile and an open dig job's tile are never taken (they stop the piece) — [{L(res.Add)}] [{L(res2.Add)}]");
        // 8b: a dropped zone — room B (3×3 = 9) with 5 of its tiles drop pins (2 × 5 > 9: the whole zone out, Dropped); a tunnel to it
        // open now is not put in, no tile of B is taken (its (14,1), no drop tile, is skipped by the zone)
        var bJ = Room(); Fill(bJ, 12, -1, 14, 1, '.');
        var mb = V3(bJ); var B = mb.ZoneAt(13, 0);
        if (B == null || B == mb.Base || B.Area != 9) { Check(false, $"8b harness: room B not a zone of 9 ({B?.Area})"); return; }
        var dropB = new AreaPins(); dropB.PinZone(new[] { (12, -1), (13, -1), (14, -1), (12, 0), (13, 0) }, false, "호스트", 1);
        var droppedB = AIBaseAreaRules.Dropped(mb, dropB);
        var nowB = Dug(Room(), (6, 0, 11, 0)); Fill(nowB, 12, -1, 14, 1, '.');
        var res3 = AIBaseAreaGrow.Count(CoreRange(mb), mb, new[] { (11, 0), (14, 1) }, Live(nowB), droppedB);
        Check(droppedB(14, 1) && !AreaTileRuns.Tiles(dropB.Drop).Contains((14, 1)) && res3.Add.Count == 0 && !res3.Add.Exists(t => B.tiles.Contains(t))
              && res3.Seeds == 1 && res3.Rejected.Count == 1 && res3.Rejected[0].Contains("another place " + B.id),
            $"8b a zone the host dropped by its majority (5 of 9): its tiles are never taken, a tunnel reaching it is not put in — {string.Join(" / ", res3.Rejected)}");
    }

    // 10: why a round cannot run
    static void Unusable()
    {
        var m = V3(Room()); var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + m.Base.id + "\"]}");
        var rec = AIBaseAreaRules.Record(m, CoreRange(m), v, "claude", "", 1);
        var disk = AIBaseAreaRules.Record(m, CoreRange(m), v, "claude", "", 1); disk.Disk = true;
        var other = AIBaseAreaRules.Record(m, CoreRange(m), v, "claude", "", 1); other.X = 1;
        Check(AIBaseAreaGrow.Unusable(true, false, rec, m) == null && AIBaseAreaGrow.Unusable(false, false, rec, m) == AIBaseAreaGrow.WhyGrowOff
              && AIBaseAreaGrow.Unusable(true, true, rec, m) == AIBaseAreaGrow.WhyStopped && AIBaseAreaGrow.Unusable(true, false, null, m) == AIBaseAreaGrow.WhyNoRecord
              && AIBaseAreaGrow.Unusable(true, false, disk, m) == AIBaseAreaGrow.WhyDisk && AIBaseAreaGrow.Unusable(true, false, rec, null) == AIBaseAreaGrow.WhyNoMap
              && AIBaseAreaGrow.Unusable(true, false, rec, AIBaseAreaMap.Build(Room(), 2)) == AIBaseAreaGrow.WhyNoEncl && AIBaseAreaGrow.Unusable(true, false, other, m) == AIBaseAreaGrow.WhyOtherPoint
              && AIBaseAreaGrow.OffFile == "basearea-grow.off" && AIBaseAreaGrow.SwitchOn("W", p => false) && !AIBaseAreaGrow.SwitchOn("W", p => p == AIBaseAreaGrow.OffPath("W"))
              && !AIBaseAreaGrow.SwitchOn("W", p => throw new IOException("x")),
            "10 a round runs only with the switch on (basearea-grow.off: off; a look that throws: off), the recognition not stopped, a record of the base point that is no disk, its judged map with the enclosure");
    }

    // 11: a small open place of the judged map (no zone) goes in with the piece; a neck open now next to it stops the piece
    static void Small()
    {
        var judged = Room(); judged.Set(8, 0, '.');
        var m = V3(judged);
        if (m.ZoneAt(8, 0) != null || m.IsGap(8, 0) || m.IsRing(8, 0)) { Check(false, "11 harness: the one-tile pocket is a zone, a gap or ring"); return; }
        var res = Grow(judged, Dug(Room(), (6, 0, 8, 0)), new[] { (6, 0) });
        var corridor = Dug(Room(), (6, 0, 28, 0));   // a long 1-wide corridor out: a neck (BASEAREAENCLOSE ②③)
        var mc = V3(corridor);
        if (!mc.IsGap(6, 0) || CoreRange(mc).Inside.Contains((6, 0))) { Check(false, "11 harness: the corridor's first tile is no neck outside the range"); return; }
        var now = Dug(Room(), (6, 0, 28, 0)); now.Set(6, 1, '.');
        var res2 = Grow(corridor, now, new[] { (6, 1) });
        Check(Same(res.Add, Box(6, 0, 8, 0)) && res2.Add.Count == 0 && res2.Rejected.Count == 1 && res2.Rejected[0].Contains("another place neck"),
            $"11 a small open place goes in with the piece ([{L(res.Add)}]); a piece next to a neck open now is not put in ({string.Join(" / ", res2.Rejected)})");
    }

    // 12: the marks — one a tile, due 5 s after the first, 4096 at most, a closed mark back once
    static void Marks()
    {
        AIBaseAreaGrowMarks.Clear();
        bool a1 = AIBaseAreaGrowMarks.Add(1, 1, "human", 10f), a2 = AIBaseAreaGrowMarks.Add(1, 1, "ai", 12f);
        bool early = AIBaseAreaGrowMarks.Due(14.999f), due = AIBaseAreaGrowMarks.Due(15f);
        var b = AIBaseAreaGrowMarks.Take();
        bool emptied = AIBaseAreaGrowMarks.Count == 0 && !AIBaseAreaGrowMarks.Due(100f);
        for (int i = 0; i <= AIBaseAreaGrowMarks.Cap; i++) AIBaseAreaGrowMarks.Add(i, 0, "human", 20f);
        int full = AIBaseAreaGrowMarks.Count; var bf = AIBaseAreaGrowMarks.Take();
        int back1 = AIBaseAreaGrowMarks.Requeue(new[] { (7, 7) }, 30f);
        var b1 = AIBaseAreaGrowMarks.Take();
        int back2 = AIBaseAreaGrowMarks.Requeue(new[] { (7, 7) }, 40f);
        bool gone = AIBaseAreaGrowMarks.Count == 0;
        AIBaseAreaGrowMarks.Clear();
        Check(a1 && !a2 && !early && due && b.Tiles.Count == 1 && b.Bys.SequenceEqual(new[] { "human", "ai" }) && emptied
              && AIBaseAreaGrowMarks.Cap == 4096 && full == 4096 && bf.Over == 1 && back1 == 1 && b1.Tiles.Count == 1 && b1.Bys.Contains("again") && back2 == 0 && gone,
            $"12 the marks: the same tile once, due at 5 s after the first (4.999 s not), 4096 at most (one over counted: {bf.Over}); 12b a closed mark back once, a second time dropped ({back1}, {back2})");
    }

    // 13: the watch after the rounds — a big room joined (not put in) is judged again (d); a small one joined nothing; tiles grown none
    static void Watch()
    {
        AreaRecord Judged(AreaInput a) { var m = V3(a); var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + m.Base.id + "\"]}"); return AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, v.Base), v, "claude", "", 1); }
        // 13a: B 5×11 (55) joined by a 3-wide tunnel (no neck): 121 → 194 > 1.25 ×
        var bigJ = Room(); Fill(bigJ, 12, -5, 16, 5, '.');
        var bigNow = Dug(Room(), (6, -1, 11, 1)); Fill(bigNow, 12, -5, 16, 5, '.');
        var g13a = Grow(bigJ, bigNow, new[] { (6, 0) });
        var w13a = AIBaseAreaWatch.Changed(Judged(bigJ), V3(bigNow));
        // 13b: B 2×2 joined by a 1-wide tunnel: 121 → 131
        var smallJ = Room(); Fill(smallJ, 12, -1, 13, 0, '.');
        var smallNow = Dug(Room(), (6, 0, 11, 0)); Fill(smallNow, 12, -1, 13, 0, '.');
        var g13b = Grow(smallJ, smallNow, new[] { (6, 0) });
        var w13b = AIBaseAreaWatch.Changed(Judged(smallJ), V3(smallNow));
        // the core room grown by 55 dug tiles (a grow round): the record widened as Pin does, the next map with them pinned
        var rec = Judged(Room()); var mr = V3(Room());
        var grown = Box(6, -5, 10, 5); var runs = AreaTileRuns.Of(grown);
        rec.Pins.PinTiles(runs, "grow", 2);
        var r = AIBaseAreaRules.Range(mr, rec.ZonesChosen).Copy();
        var after = Dug(Room(), (6, -5, 10, 5));
        AIBaseAreaRules.AddLive(r, runs, Live(after));
        rec.SetInside(r.Inside); rec.Edge.Clear(); rec.Edge.AddRange(r.Edge); rec.Doors.Clear(); rec.Doors.AddRange(r.Doors);
        var pinnedNow = Dug(Room(), (6, -5, 10, 5)); foreach (var t in grown) pinnedNow.pinned.Add(t);
        var wGrown = AIBaseAreaWatch.Changed(rec, V3(pinnedNow));
        Check(g13a.Add.Count == 0 && w13a.Cases.Contains("d") && g13b.Add.Count == 0 && w13b.Cases.Count == 0 && wGrown.Cases.Count == 0,
            $"13a a big room joined is not put in and the watch judges again (d): [{string.Join(",", w13a.Cases)}]; 13b a small room joined: not put in, no case [{string.Join(",", w13b.Cases)}] (the watch does not judge it); the grown tiles make no a · c · d · d′ [{string.Join(",", wGrown.Cases)}]");
        // 13c: d′ counts the dug tiles out (OwnArea) — the core room judged at 868 tiles (BigRoom with x 10..18 walls) grown by 279
        // dug tiles to 1147: the watch map with them pinned gives no d′ (868 ≤ 1024); the same map with no pinned gives d′ (1147 > 1024)
        var bigRoomJ = BigRoom(); Fill(bigRoomJ, 10, -15, 18, 15, '#');
        var mbr = V3(bigRoomJ);
        if (mbr.Base == null || mbr.Base.Area != 868 || mbr.Base.Wide) Check(false, $"13c harness: the judged core room is not 868 tiles, not wide ({mbr.Base?.Area})");
        else
        {
            var recBig = Judged(bigRoomJ);
            var dugBig = Box(10, -15, 18, 15);
            recBig.Pins.PinTiles(AreaTileRuns.Of(dugBig), "grow", 2);
            var inBig = recBig.InsideTiles(); inBig.UnionWith(dugBig); recBig.SetInside(inBig);
            var watchPinned = BigRoom(); foreach (var t in dugBig) watchPinned.pinned.Add(t);
            var wPinned = AIBaseAreaWatch.Changed(recBig, V3(watchPinned));
            var wPlain = AIBaseAreaWatch.Changed(recBig, V3(BigRoom()));
            Check(recBig.InsideTiles().Count == 1147 && !wPinned.Cases.Contains("d'") && !wPinned.Cases.Contains("d") && wPlain.Cases.Contains("d'"),
                $"13c the core room grown by 279 dug tiles to 1147: no d′ while they are pinned (its own 868) [{string.Join(",", wPinned.Cases)}]; the same map with none pinned: d′ [{string.Join(",", wPlain.Cases)}]");
        }
        // 14: the next judgement keeps them — the core room explicitly chosen, or empty base [] (PutBase puts the core room in, not empty_core)
        var m2 = V3(pinnedNow);
        var v2 = AIBaseAreaRules.Check(m2, "{\"base\":[\"" + m2.Base.id + "\"]}"); var e2 = AIBaseAreaRules.Check(m2, "{\"base\":[],\"why\":\"x\"}");
        var acc = AIBaseAreaRules.Accepted(m2, v2, rec.Pins, new List<string>(), null, out _);
        var accE = AIBaseAreaRules.Accepted(m2, e2, rec.Pins, new List<string>(), null, out bool ec);
        Check(m2.Base.pinned == 55 && grown.All(acc.Inside.Contains) && grown.All(accE.Inside.Contains) && !ec && !e2.Empty && e2.AddedBase,
            $"14 the next judgement's range keeps the grown tiles (the core room {m2.Base.Area} tiles, {m2.Base.pinned} dug) — chosen or omitted (core room put in)");
    }

    // a room 37×31 (1147 tiles) round the base point, its enclosure widened by laid floor (a trace, no strong one)
    static AreaInput BigRoom()
    {
        var a = AreaInput.Blank("grow", 0, 0, 30, '#');
        Fill(a, -18, -15, 18, 15, '.');
        foreach (var t in new[] { (12, 0), (-12, 0), (12, 12), (-12, 12), (12, -12), (-12, -12) }) a.Set(t.Item1, t.Item2, '=');
        return a;
    }

    // 16 · 17: the dug tiles out of the wide rule and the core room's bar
    static void Size()
    {
        var plain = V3(BigRoom());
        if (plain.Base == null || plain.Base.Area != 1147 || plain.Base.edge || plain.Base.Strong) { Check(false, $"16 harness: the big room is not 1147 tiles inside the window ({plain.Base?.Area})"); return; }
        var a = BigRoom(); foreach (var t in Box(10, -15, 18, 15)) a.pinned.Add(t);
        var m = V3(a); var z = m.Base;
        string line = AIBaseAreaMap.ZoneLine(m, z);
        var b = BigRoom(); foreach (var t in Box(17, -15, 18, 15)) b.pinned.Add(t);
        var mb = V3(b);
        Check(plain.Base.Wide && AIBaseAreaMap.AlwaysBase(plain) == null
              && z.pinned == 279 && z.OwnArea == 868 && !z.Wide && !z.EdgeWideOwn && AIBaseAreaMap.AlwaysBase(m) == z && AIBaseAreaRules.CoreRoom(m, "llm") != null
              && a.pinned.All(CoreRange(m).Inside.Contains) && line.StartsWith(z.id + ": 1147칸 (판 칸 279) x", StringComparison.Ordinal) && !line.Contains("넓음")
              && mb.Base.pinned == 62 && mb.Base.Wide && AIBaseAreaMap.AlwaysBase(mb) == null,
            $"16 the core room of 868 open + 279 dug tiles: not wide, always the base, the code's core room, the dug tiles in the range, its line '{line.Substring(0, Math.Min(40, line.Length))}…'; 17 1085 open + 62 dug: wide, no core room");
    }

    // 18: a zone at the window's edge (r 20) — 377 open + 104 dug: not wide (no wide warning) but the wider window asked; no dug: wide and asked
    static AreaInput EdgeRoom()
    {
        var a = AreaInput.Blank("grow", 0, 0, 20, '#');
        Fill(a, -16, -6, 20, 6, '.'); a.Set(12, 0, '='); a.Set(18, 0, '=');
        return a;
    }
    static void EdgeWindow()
    {
        var plain = V3(EdgeRoom());
        if (plain.Base == null || !plain.Base.edge || plain.Base.Area != 481) { Check(false, $"18 harness: the room does not reach the window's edge with 481 tiles ({plain.Base?.Area}, edge {plain.Base?.edge})"); return; }
        var a = EdgeRoom(); foreach (var t in Box(-16, -6, -9, 6)) a.pinned.Add(t);
        var m = V3(a);
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + m.Base.id + "\"]}");
        var v0 = AIBaseAreaRules.Check(plain, "{\"base\":[\"" + plain.Base.id + "\"]}");
        // the watch on the same maps (the record of that judgement, its dug tiles pinned): d′ only with no dug tiles (481 at the edge)
        var rec = AIBaseAreaRules.Record(m, AIBaseAreaRules.Range(m, v.Base), v, "claude", "", 1);
        rec.Pins.PinTiles(AreaTileRuns.Of(Box(-16, -6, -9, 6)), "grow", 2);
        var rec0 = AIBaseAreaRules.Record(plain, AIBaseAreaRules.Range(plain, v0.Base), v0, "claude", "", 1);
        var w18 = AIBaseAreaWatch.Changed(rec, m); var w18p = AIBaseAreaWatch.Changed(rec0, plain);
        Check(m.Base.pinned == 104 && !m.Base.Wide && m.Base.EdgeWide && !m.Base.EdgeWideOwn && v.Wide.Count == 0 && v.AskWider && !v.Warnings.Exists(w => w.StartsWith("넓음", StringComparison.Ordinal))
              && plain.Base.Wide && v0.Wide.Contains(plain.Base.id) && v0.AskWider && !w18.Cases.Contains("d'") && w18p.Cases.Contains("d'"),
            $"18 a zone at the window's edge kept from wide by its dug tiles still asks the wider window (every tile counted), with no wide warning and no d′ [{string.Join(",", w18.Cases)}]; with no dug tiles: wide, asked, d′ [{string.Join(",", w18p.Cases)}] — [{string.Join(" / ", v.Warnings)}]");
    }

    // 19: an input with no dug tiles is as before — the file, the hash, the map text, the wide rule
    static void NoPins()
    {
        var a = Room(); string text = AreaInput.Write(a), hash = AIBaseAreaMap.MapHash(a);
        a.pinned.Add((6, 0)); string hashP = AIBaseAreaMap.MapHash(a), textP = AreaInput.Write(a);
        a.pinned.Clear();
        bool rule = true;
        foreach (var mm in new[] { V3(Room()), V3(BigRoom()), V3(EdgeRoom()), AIBaseAreaMap.Build(BaseAreaTests.BusyMap()) })
            foreach (var z in mm.Zones) rule &= z.pinned == 0 && z.OwnArea == z.Area && z.Wide == (z.EdgeWide || z.Area > AIBaseAreaMap.WideTiles && !z.Strong);
        Check(!text.Contains("pinned") && AreaInput.Write(a) == text && AIBaseAreaMap.MapHash(a) == hash && hashP != hash && textP.Contains("\"pinned\":[[6,0]]")
              && rule && !AIBaseAreaMap.MapText(V3(BigRoom())).Contains("판 칸"),
            "19 no dug tiles: the map file, the hash and the map text byte for byte as before, the wide rule as before; a dug tile: in the file and the hash");
    }

    // 20: a room the host added, widened by dug tiles past half — still added (the majority of its own tiles); dropped the same way
    static void HostPins()
    {
        var judged = Room(); Fill(judged, 10, -12, 13, 12, '.');   // X: 4×25 = 100
        var mj = V3(judged); var X = mj.ZoneAt(11, 0);
        if (X == null || X == mj.Base || X.Area != 100) { Check(false, $"20 harness: room X not a zone of 100 ({X?.Area})"); return; }
        var grown = new List<(int x, int y)>(); grown.AddRange(Box(14, -12, 16, 12)); grown.AddRange(Box(10, 13, 16, 16)); grown.AddRange(Box(10, -16, 16, -13));
        var add = new AreaPins(); add.PinZone(X.tiles, true, "호스트", 1); add.PinTiles(AreaTileRuns.Of(grown), "grow", 2);
        var now = Room(); Fill(now, 10, -12, 13, 12, '.'); foreach (var t in grown) { now.Set(t.x, t.y, '.'); now.pinned.Add(t); }
        var m = V3(now); var X2 = m.ZoneAt(11, 0);
        var w = new List<string>();
        var r = AIBaseAreaRules.ApplyPins(m, CoreRange(m), add, w);
        var drop = new AreaPins(); drop.PinZone(X.tiles, false, "호스트", 1); drop.PinTiles(AreaTileRuns.Of(grown), "grow", 2);
        var dropped = AIBaseAreaRules.Dropped(m, drop);
        var r2 = AIBaseAreaRules.ApplyPins(m, AIBaseAreaRules.Range(m, new[] { m.Base.id, X2.id }), drop, new List<string>());
        var rec = new AreaRecord { Pins = drop };
        Check(X2 != null && X2.Area == 231 && X2.pinned == 131 && r.Zones.Contains(X2.id) && X.tiles.All(r.Inside.Contains) && w.Count == 0
              && dropped(15, 0) && !r2.Zones.Contains(X2.id) && !r2.Inside.Contains((11, 0)) && AIBaseAreaWatch.Decided(rec, X2),
            $"20 the host's added room grown by 131 dug tiles (231): still put in by its own 100 (no 'bigger zone' warning: {string.Join(" / ", w)}); its drop the same — the zone dropped (Dropped, ApplyPins), the watch's 'decided'");
        // 20b: the question's 'pinned by the host' (AIBaseAreaAsk.Strange) — X with laid floor at (11,0) (a person's trace, 231 > 30) left
        // unsure: asked with no pins; not asked with the host's add or drop on its 100 tiles while the 131 dug tiles are pinned (2 × 100 >
        // 100); asked again on the same map with none pinned (2 × 100 ≤ 231) — the question counts its own tiles, not the dug ones
        AreaInput AskMap(bool pinned)
        {
            var a = Room(); Fill(a, 10, -12, 13, 12, '.'); a.Set(11, 0, '=');
            foreach (var t in grown) { a.Set(t.x, t.y, '.'); if (pinned) a.pinned.Add(t); }
            return a;
        }
        bool Asked(AreaMap mm, AreaPins pp)
        {
            var z = mm.ZoneAt(11, 0);
            var v = AIBaseAreaRules.Check(mm, "{\"base\":[\"" + mm.Base.id + "\"],\"unsure\":[\"" + z.id + "\"]}");
            return v.Ok && v.Unsure.Contains(z.id) && AIBaseAreaAsk.Strange(mm, v, CoreRange(mm), null, pp).Exists(p => p.Zone == z && p.Why == "unsure");
        }
        var ma = V3(AskMap(true)); var mn = V3(AskMap(false)); var Xa = ma.ZoneAt(11, 0); var Xn = mn.ZoneAt(11, 0);
        if (Xa == null || Xn == null || Xa.Area != 231 || Xa.pinned != 131 || Xn.pinned != 0 || !Xa.HumanNoRail || Xa.Strong) { Check(false, $"20b harness: X with floor not 231 tiles ({Xa?.Area}, dug {Xa?.pinned})"); return; }
        Check(Asked(ma, null) && !Asked(ma, add) && !Asked(ma, drop) && Asked(mn, add) && Asked(mn, drop),
            "20b the question: the host's added or dropped room grown by dug tiles stays 'decided by the host' (not asked) by its own tiles; counted with the dug tiles it would be asked");
    }

    // 21: pinned through the map file and the hash
    static void MapFile()
    {
        var a = Dug(Room(), (6, 0, 8, 0)); a.pinned.Add((6, 0)); a.pinned.Add((8, 0)); a.pinned.Add((7, 0));
        bool ok = AreaInput.TryRead(AreaInput.Write(a), out var b, out string why);
        var c = Dug(Room(), (6, 0, 8, 0)); c.pinned.Add((6, 0)); c.pinned.Add((7, 0));
        Check(ok && b.pinned.SetEquals(a.pinned) && AIBaseAreaMap.MapHash(b) == AIBaseAreaMap.MapHash(a) && AIBaseAreaMap.MapHash(c) != AIBaseAreaMap.MapHash(a)
              && V3(b).Base.pinned == 3,
            $"21 the dug tiles written and read back (the same set, the same hash; the zones count them again); one dug tile more: another hash {why}");
    }

    // 22: a door 1×2 laid on both its tiles — the 2-wide tunnel stops at it; the door window is the enclosure box's half width + 1
    // 3d (실기 판 10): a door hung on a range tile (grown earlier) — the piece dug past it touches the range only through the door: not
    // put in; the same place with no door: put in; a range tile walled up again next to the piece does not join it, another range
    // tile open now still does
    static void DoorOnRange()
    {
        var m = V3(Room());
        AreaRange R() { var r = CoreRange(m); r.Inside.Add((6, 0)); r.Inside.Add((7, 0)); return r; }   // (6,0) · (7,0) grown before
        var past = Dug(Room(), (6, 0, 10, 0));
        var door = AIBaseAreaGrow.Count(R(), m, new[] { (10, 0) }, Live(past, new HashSet<(int x, int y)> { (7, 0) }), null);
        var open = AIBaseAreaGrow.Count(R(), m, new[] { (10, 0) }, Live(past), null);
        var filled = Dug(Room(), (6, 0, 6, 1), (7, 1, 7, 1));   // (7,0) a wall again; (6,1) · (7,1) dug
        var side = AIBaseAreaGrow.Count(R(), m, new[] { (7, 1) }, Live(filled), null);
        var alone = AIBaseAreaGrow.Count(R(), m, new[] { (8, 0) }, Live(Dug(Room(), (6, 0, 6, 0), (8, 0, 8, 0))), null);   // (7,0) a wall again, (8,0) dug
        Check(door.Add.Count == 0 && door.Rejected.Count == 1 && door.Rejected[0].Contains("not next to the range") && door.Seeds == 1
              && Same(open.Add, Box(8, 0, 10, 0)) && open.Rejected.Count == 0
              && Same(side.Add, new[] { (7, 1), (6, 1) }) && alone.Add.Count == 0 && alone.Rejected.Count == 1 && alone.Rejected[0].Contains("not next to the range"),
            $"3d a door on a grown range tile: the room past it not put in ({string.Join(" / ", door.Rejected)}); no door: put in [{L(open.Add)}]; a range tile walled again joins nothing ({string.Join(" / ", alone.Rejected)}), a piece also next to a range tile open now is put in [{L(side.Add)}]");
    }

    static void DoorSize()
    {
        var doors = new HashSet<(int x, int y)>(); AIBaseAreaGrow.DoorTiles(doors, 8, 0, 1, 2, 0, 0);
        var one = new HashSet<(int x, int y)>(); AIBaseAreaGrow.DoorTiles(one, 3, 3, 0, 0, 0, 0);
        var res = Grow(Room(), Dug(Room(), (6, 0, 10, 1)), new[] { (6, 0), (10, 1) }, doors);
        var m = V3(Room()); var dw = AIBaseAreaGrow.DoorWindow(m.Encl);
        Check(doors.SetEquals(new[] { (8, 0), (8, 1) }) && one.SetEquals(new[] { (3, 3) }) && Same(res.Add, Box(6, 0, 7, 1)) && res.Rejected.Count == 1
              && dw.x == 0 && dw.y == 0 && dw.r == AIBaseAreaEnclose.Seed + 1,
            $"22 a 1×2 door laid on both tiles stops a 2-wide tunnel ([{L(res.Add)}]); the door window ({dw.x},{dw.y}) r {dw.r}");
    }

    static string Src(string name) => System.IO.File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int j = b; j < src.Length; j++) { if (src[j] == '{') depth++; else if (src[j] == '}' && --depth == 0) return src.Substring(i, j - i + 1); }
        return "";
    }

    // 15 · 23 · 24: the game side
    static void Sources()
    {
        string s = NoComments(Src("AIBaseArea.cs")), watch = NoComments(Src("AIBaseAreaGrowWatch.cs")), mine = Src("AIMineSkill.cs");
        string frame = Body(s, "public static void Frame(bool hosted, World server)"), gf = Body(s, "static void GrowFrame(World server, float now)");
        string gw = Body(s, "static void GrowWatch(World server, AreaMap m, float now)"), gr = Body(s, "static void GrowRound(World server, AreaRecord rec, AreaMap m, float now)");
        string pin = Body(s, "static bool Pin(AreaRecord rec, IList<(int y, int x0, int x1)> runs, string by, string how)");
        int attach = frame.IndexOf("if (_pending.Count > 0) AttachPending();", StringComparison.Ordinal), grow = frame.IndexOf("if (on) { try { GrowFrame(server, now); } catch (Exception e)", StringComparison.Ordinal);
        Check(mine.Contains("            AIBaseAreaGrowMarks.Add(_target.x, _target.y, \"ai\", now);\n") && Regex.Matches(mine, @"AIBaseAreaGrowMarks\.").Count == 1 && !Src("AIPlace.cs").Contains("AIBaseAreaGrowMarks")
              && attach > 0 && grow > attach && Regex.Matches(s, @"GrowFrame\(server, now\)").Count == 1
              && gf.IndexOf("AIBaseAreaGrow.Unusable(GrowOn, _set?.Stopped != null, rec, m)", StringComparison.Ordinal) > 0 && gf.Contains("AIBaseAreaGrowMarks.Clear();") && gf.Contains("GrowRound(server, rec, m, now)")
              && gw.Contains("AIPlayerSpikeMod.IsAiPlayer(p)") && gw.Contains("simulation.AddSystemToUpdateList(watch);") && gw.Contains("server.GetExistingSystemManaged<HumanTileHitObservationSystem>() == null") && gw.Contains("HumanTileHitObservationSystem.HumansAt = now;")
              && gr.Contains("_growDoors = doors;") && gr.Contains("finally { _growDoors = null; }") && gr.Contains("Pin(rec, AreaTileRuns.Of(res.Add), \"grow\", \" (grow)\")") && gr.Contains("AIBaseAreaGrowMarks.Requeue(res.Closed, now)") && gr.Contains("AIFrameProf.Add(\"basearea.grow\", ms);")
              && pin.Contains("_growDoors != null && _growDoors.Contains((x, y)) ? 'D' : AIBaseAreaRead.LiveCode(tr, x, y)")
              && Body(s, "static void Moats()").Contains("AIFrameProf.Add(\"basearea.moat\", MsSince(t0));")
              && Body(s, "static void Enter(string w)").Contains("GrowReset();") && Body(s, "static void Leave(string why)").Contains("GrowReset();"),
            "15 the marks: MineSkill's mined wall (one line), no member's placing; the round in Frame after the kept dug tiles (the switch on), Unusable first (the marks dropped), the watch added once with the people not AI near the base, Pin by grow with the doors, the closed marks back, the timings; reset on entering and leaving");
        int stale = watch.IndexOf("UnityEngine.Time.realtimeSinceStartup - HumansAt > StaleSec", StringComparison.Ordinal), buf = watch.IndexOf("GetBuffer<TileDamageBuffer>", StringComparison.Ordinal);
        Check(watch.Contains("[DisableAutoCreation]") && watch.Contains("[UpdateInGroup(typeof(Unity.NetCode.PredictedSimulationSystemGroup))]") && watch.Contains("[UpdateAfter(typeof(PlayerAttackSystem))]") && watch.Contains("[UpdateBefore(typeof(TileDamageSystem))]")
              && watch.Contains("internal const float StaleSec = 2f;") && stale > 0 && buf > stale && watch.Contains("Humans.Contains(hit.causedByEntity)") && watch.Contains("AIBaseAreaGrowMarks.Add(hit.position.x, hit.position.y, \"human\", now)")
              && watch.Contains("catch (Exception e) { Broken = true; Humans.Clear();"),
            "23 the tile hit watch: between the player attack and the tile damage systems, a list older than 2 s not read (the check before the buffer), the people's hits only, off for the world on an exception");
        string load = Body(s, "static void PumpMapLoad()"), done = Body(s, "static void ReadDone(JudgeJob job, AreaInput a)"), wr = Body(s, "static void WatchRead(int gen, AreaInput a)");
        int dp = done.IndexOf("PinnedInto(a, rec);", StringComparison.Ordinal), dt = done.IndexOf("Task.Run(", StringComparison.Ordinal);
        int wp = wr.IndexOf("PinnedInto(a, wrec);", StringComparison.Ordinal), wt = wr.IndexOf("Task.Run(", StringComparison.Ordinal);
        Check(load.Length > 0 && !load.Contains("Pins") && !load.Contains("PinnedInto") && dp > 0 && dt > dp && done.Contains("if (rec != null && rec.X == job.X && rec.Y == job.Y) PinnedInto(a, rec);") && wp > 0 && wt > wp
              && Regex.Matches(s, @"PinnedInto\(a, ").Count == 2 && Body(s, "static void PinnedInto(AreaInput a, AreaRecord rec)").Contains("rec.Pins.DugTiles()"),
            "24 the dug tiles put on the judgement's and the watch's input on the game thread before the worker builds the map; the map file read again (PumpMapLoad) keeps the file's own, rec.Pins not read there");
    }
}
