// BaseAreaWatchTests — 기지범위LLM S4 C3 (Core/AIBaseAreaWatch.cs; design-s4.md 10장 · 6.9, 2026-11-15): the big-change watch on
// made-up maps (a hole, a new room, walled up, widened, joined to a cave, the unloaded loaded, only a door's kind, a rail-only
// tunnel, fewer objects; widened by digging, a hole by an open dig job), the wider window (64 → 96 → 128), and the wiring.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class BaseAreaWatchTests
{
    public static void Run() { Maps(); OpenedWallCoords(); Digs(); Guard(); Wider(); Review(); Wiring(); }

    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Ring(AreaInput a, int x0, int y0, int x1, int y1, char c) { Fill(a, x0, y0, x1, y0, c); Fill(a, x0, y1, x1, y1, c); Fill(a, x0, y0, x0, y1, c); Fill(a, x1, y0, x1, y1, c); }
    static void Obj(AreaInput a, string id, string kind, int x, int y) { var o = new AreaObject { id = id, kind = kind }; o.tiles.Add((x, y)); a.objects.Add(o); a.Set(x, y, kind == "door" || kind == "owndoor" ? 'D' : 'O'); }

    // the base room A (made walls, a bed) round the core, a door east to room B (a chest); doorKind: the door object's kind
    static AreaInput Base(string doorKind = "door")
    {
        var a = AreaInput.Blank("w", 0, 0, 64);
        a.hasCore = true;
        Ring(a, -5, -5, 5, 5, 'B'); Fill(a, -4, -4, 4, 4, '.'); Obj(a, "Bed", "bed", -2, 2);
        Ring(a, 5, -3, 11, 3, 'B'); Fill(a, 6, -2, 10, 2, '.'); Obj(a, "InventoryChest", "chest", 8, 0);
        Obj(a, "WoodDoor", doorKind, 5, 0);
        return a;
    }
    // the judge's record of A and B on the base map (as C5 saves it)
    static AreaRecord Judged(AreaInput a, AreaPins pins = null)
    {
        var m = AIBaseAreaMap.Build(a);
        var v = AIBaseAreaRules.Check(m, "{\"base\":[\"" + m.ZoneAt(0, 0).id + "\",\"" + m.ZoneAt(8, 1).id + "\"]}");
        var r = AIBaseAreaRules.Range(m, v.Base);
        if (pins != null) r = AIBaseAreaRules.ApplyPins(m, r, pins, null);
        var rec = AIBaseAreaRules.Record(m, r, v, "claude", "", 1);
        if (pins != null) rec.Pins = pins;
        return rec;
    }
    static WatchVerdict W(AreaRecord rec, AreaInput now, int prev = -1, IEnumerable<(int y, int x0, int x1)> digs = null) => AIBaseAreaWatch.Changed(rec, AIBaseAreaMap.Build(now), prev, digs);
    static string S(WatchVerdict w) => $"[{string.Join(",", w.Cases)}]{(w.Rejudge ? " 다시" : "")}{(w.Passed ? " 넘김" : "")}";

    static void Maps()
    {
        var rec = Judged(Base());
        var same = W(rec, Base());
        // 1 · a hole: three tiles of A's north wall dug out into the rock (the room 3 tiles bigger): told, not judged again
        var hole = Base(); Fill(hole, -1, 5, 1, 5, '.');
        var wHole = W(rec, hole);
        // 2 · a new room north of A by a door: two chests, a workbench, a bed (4 strong)
        var room = Base(); Ring(room, -4, 5, 4, 11, 'B'); Fill(room, -3, 6, 3, 10, '.'); Obj(room, "WoodDoor", "door", 0, 5);
        Obj(room, "InventoryChest", "chest", -2, 8); Obj(room, "InventoryChest", "chest", -1, 8); Obj(room, "WoodenWorkBench", "station", 1, 8); Obj(room, "Bed", "bed", 2, 8);
        var wRoom = W(rec, room);
        // 3 · walled up: 18 of A's 81 tiles (22 %) filled
        var walled = Base(); Fill(walled, 2, -4, 4, 1, '#');
        var wWall = W(rec, walled);
        // 4 · widened: A's west wall taken down and the floor laid 10 tiles further (81 → 171)
        var wide = Base(); Fill(wide, -15, -5, -5, 5, 'B'); Fill(wide, -14, -4, -4, 4, '.');
        var wWide = W(rec, wide);
        // 5 · joined to a cave: a hole in A's south wall to a big empty cave (the base zone wide)
        var cave = Base(); Fill(cave, -30, -64, 30, -7, '.'); Fill(cave, 0, -6, 0, -5, '.');   // the cave to the window's edge: wide (EdgeWide) though the bed is in it
        var wCave = W(rec, cave);
        // 6 · the unloaded round the range loaded now (the record's warning)
        var holed = Base(); holed.Set(-5, -2, '?');
        var recQ = Judged(holed);
        var wQ = W(recQ, Base());
        // 7 · only a door's kind differs (another member read it: owndoor)
        var wDoor = W(rec, Base("owndoor"));
        // 8 · a new tunnel of rails by a door — and the same tunnel of plain floor
        AreaInput Tunnel(bool rails) { var t = Base(); Obj(t, "WoodDoor", "door", -5, 0); Fill(t, -30, 0, -6, 0, '='); if (rails) for (int x = -30; x <= -6; x++) t.rails.Add((x, 0)); return t; }
        var wRail = W(rec, Tunnel(true)); var wFloor = W(rec, Tunnel(false));
        Program.Check(same.Cases.Count == 0 && !same.Rejudge
                      && wHole.Cases.SequenceEqual(new[] { "a" }) && !wHole.Rejudge && wHole.Opened == 3
                      && wRoom.Cases.SequenceEqual(new[] { "b" }) && wRoom.Rejudge
                      && wWall.Cases.SequenceEqual(new[] { "c" }) && wWall.Rejudge
                      && wWide.Cases.Contains("d") && wWide.Rejudge
                      && wCave.Cases.Contains("d'") && !wCave.Cases.Contains("d") && !wCave.Rejudge
                      && recQ.Warnings.Exists(x => x.Contains("로드 안 된 칸")) && recQ.Partial && wQ.Cases.SequenceEqual(new[] { "e" }) && wQ.Rejudge   // bu02 곁 결함: one unseen tile seen is no p (8 at least) — e (the warning loaded) judges again
                      && wDoor.Cases.Count == 0 && !wDoor.Rejudge
                      && wRail.Cases.Count == 0 && wFloor.Cases.SequenceEqual(new[] { "b" }),
            $"BASEAREAWATCH maps (10장): none {S(same)} · a hole {S(wHole)} · a new room {S(wRoom)} · walled {S(wWall)} · widened {S(wWide)} · a cave {S(wCave)} · loaded {S(wQ)} · door kind {S(wDoor)} · rail tunnel {S(wRail)} / floor {S(wFloor)}");
        Program.Check(wHole.Why.Single() == "기지 벽 3칸 열려 있음 (예: (-1,5), (0,5), (1,5))"
            && wHole.OpenedWallNote == wHole.Why.Single()
            && wRoom.Why.Single().StartsWith("새 사람 흔적 구역") && wWide.Why.Exists(x => x.StartsWith("범위 구역이 커짐(106 → 196칸")),
            "BASEAREAWATCH maps: the report lines — " + string.Join(" / ", wHole.Why.Concat(wRoom.Why).Concat(wWide.Why)));
    }

    static void OpenedWallCoords()
    {
        var rec = Judged(Base());

        // 4 opened edge tiles across south and north walls: sorted deterministically (y asc, x asc), no ellipsis
        var hole4 = Base();
        hole4.Set(1, 5, '.'); hole4.Set(-1, 5, '.'); hole4.Set(2, -5, '.'); hole4.Set(-2, -5, '.');
        var w4 = W(rec, hole4);
        string want4 = "기지 벽 4칸 열려 있음 (예: (-2,-5), (2,-5), (-1,5), (1,5))";
        Program.Check(w4.Opened == 4 && w4.OpenedWallNote == want4 && w4.Why.Single() == want4,
            $"BASEAREAWATCH opened wall coords (4 tiles deterministic): {w4.OpenedWallNote}");

        // 6 opened edge tiles: capped to first 4 in (y asc, x asc) order with trailing ellipsis
        var hole6 = Base();
        Fill(hole6, -2, -5, 0, -5, '.');
        Fill(hole6, -1, 5, 1, 5, '.');
        var w6 = W(rec, hole6);
        string want6 = "기지 벽 6칸 열려 있음 (예: (-2,-5), (-1,-5), (0,-5), (-1,5) …)";
        Program.Check(w6.Opened == 6 && w6.OpenedWallNote == want6 && w6.Why.Single() == want6,
            $"BASEAREAWATCH opened wall coords (6 tiles truncated with ellipsis): {w6.OpenedWallNote}");

        // Exempt tiles (open dig job + 8 neighbours) and door tiles are excluded from opened coordinates
        var holeMix = Base();
        Fill(holeMix, -2, -5, 0, -5, '.');
        Fill(holeMix, -1, 5, 1, 5, '.');
        var openDig = new List<(int y, int x0, int x1)> { (6, -1, 1) };
        var wMix = W(rec, holeMix, -1, openDig);
        string wantMix = "기지 벽 3칸 열려 있음 (예: (-2,-5), (-1,-5), (0,-5))";
        Program.Check(wMix.Opened == 3 && wMix.OpenedWallNote == wantMix && wMix.Why.Single() == wantMix,
            $"BASEAREAWATCH opened wall coords (excludes exempt dig and door tiles): {wMix.OpenedWallNote}");
    }

    static void Digs()
    {
        // widened by digging (add_tiles): the same 10 tiles west as above, but the dug tiles — no d, no a
        var dugTiles = new List<(int x, int y)>(); for (int x = -15; x <= -5; x++) for (int y = -4; y <= 4; y++) dugTiles.Add((x, y));
        var pins = new AreaPins(); pins.PinTiles(AreaTileRuns.Of(dugTiles), "dig:d1", 1);
        var rec = Judged(Base(), pins);
        var wide = Base(); Fill(wide, -15, -5, -5, 5, 'B'); Fill(wide, -14, -4, -4, 4, '.');
        var w = W(rec, wide);
        Program.Check(w.Cases.Count == 0 && !w.Rejudge && rec.Inside.Count > 0,
            $"BASEAREAWATCH digs (6.6 · 10장 d): a base widened by the members' digging (add_tiles) is no change {S(w)}");
        // a hole in the edge where an open dig job works (its tiles and their 8 neighbours): a does not count it
        var plain = Judged(Base());
        var hole = Base(); Fill(hole, -1, 5, 1, 5, '.'); Fill(hole, -1, 6, 1, 7, '.');
        var open = new List<(int y, int x0, int x1)> { (6, -1, 1), (7, -1, 1) };
        var wDig = W(plain, hole, -1, open); var wNo = W(plain, hole);
        Program.Check(wDig.Opened == 0 && !wDig.Cases.Contains("a") && wNo.Cases.Contains("a"),
            $"BASEAREAWATCH digs (6.7 · 10장 a): a hole by an open dig job is the members' (not counted) {S(wDig)}; without the job it is {S(wNo)}");
        var ex = AIBaseAreaWatch.Exempt(rec, open);
        Program.Check(ex.Contains((0, 5)) && ex.Contains((-2, 8)) && ex.Contains((-15, 0)) && !ex.Contains((0, 9)),
            "BASEAREAWATCH digs: the exempt tiles — the dug tiles and the open job's tiles with their 8 neighbours");
    }

    static void Guard()
    {
        var rec = Judged(Base());
        var fewer = Base(); fewer.objects.RemoveAt(0); Fill(fewer, -1, 5, 1, 5, '.');
        var w = W(rec, fewer, 10); var ok = W(rec, fewer, 2);
        Program.Check(w.Passed && w.Cases.Count == 0 && !w.Rejudge && !ok.Passed && ok.Cases.Contains("a"),
            $"BASEAREAWATCH guard (4장): fewer than 90 % of the objects judged before → the round is not compared {S(w)}; enough → compared {S(ok)}");
    }

    static void Wider()
    {
        var rec = Judged(Base());
        var st = new WiderState();
        int none = AIBaseAreaWatch.Wider(rec, st, true, 1000, out _);
        Program.Check(!AIBaseAreaWatch.ReachEdge(rec) && none == 0 && st.ReachSince == -1 && AIBaseAreaWatch.ReadR(rec) == 64 && AIBaseAreaWatch.ReadR(new AreaRecord()) == 20 && AIBaseAreaWatch.NextR(20) == 40 && AIBaseAreaWatch.NextR(40) == 64
                      && AIBaseAreaWatch.ReadR(new AreaRecord { R = 96 }) == 96 && AIBaseAreaWatch.NextR(64) == 96 && AIBaseAreaWatch.NextR(96) == 128 && AIBaseAreaWatch.NextR(128) == 0,
            "BASEAREAWATCH wider (6.9): a range off the edge is not widened; the watch compares at max(20, the record's r); 기지범위 v2: 20 → 40 → 64 → 96 → 128 → none");
        // a dug tile on the edge column (x = 64), then outside the window (x = 70)
        var p = new AreaPins(); p.PinTiles(new List<(int y, int x0, int x1)> { (0, 64, 64) }, "dig:d1", 1); rec.Pins = p;
        var p2 = new AreaPins(); p2.PinTiles(new List<(int y, int x0, int x1)> { (0, 70, 70) }, "dig:d2", 1);
        var out1 = Judged(Base()); out1.Pins = p2;
        int early = AIBaseAreaWatch.Wider(rec, st, false, 1000, out _);
        int at30 = AIBaseAreaWatch.Wider(rec, st, false, 1000 + 30 * 60, out string why30);
        int notTaken = AIBaseAreaWatch.Wider(rec, st, false, 1000 + 30 * 60 + 60, out _);   // the trigger was limited: not marked, given again
        AIBaseAreaWatch.Done(st, 96);
        int again = AIBaseAreaWatch.Wider(rec, st, true, 1000 + 31 * 60, out _);
        Program.Check(AIBaseAreaWatch.ReachEdge(rec) && AIBaseAreaWatch.ReachEdge(out1) && early == 0 && st.ReachSince == 1000 && at30 == 96 && why30.Contains("30분") && notTaken == 96 && again == 0,
            $"BASEAREAWATCH wider: a dug tile on the edge or outside reaches it; at the edge for 30 minutes → r=96 ({why30}); not taken (limited) → given again (검수 M1); Done → not again");
        var st2 = new WiderState();
        int onEnd = AIBaseAreaWatch.Wider(rec, st2, true, 50, out string whyEnd); AIBaseAreaWatch.Done(st2, onEnd);
        rec.R = 96; rec.LoX = -96; rec.LoY = -96; rec.N = 193; p.PinTiles(new List<(int y, int x0, int x1)> { (0, 96, 96) }, "dig:d1", 2);
        int to128 = AIBaseAreaWatch.Wider(rec, st2, true, 60, out _); AIBaseAreaWatch.Done(st2, to128);
        rec.R = 128; rec.LoX = -128; rec.LoY = -128; rec.N = 257; p.PinTiles(new List<(int y, int x0, int x1)> { (0, 128, 128) }, "dig:d1", 3);
        int past = AIBaseAreaWatch.Wider(rec, st2, true, 70, out string why128), past2 = AIBaseAreaWatch.Wider(rec, st2, true, 80, out string why128b);
        Program.Check(onEnd == 96 && whyEnd.Contains("일감이 끝남") && to128 == 128 && past == 0 && why128 == "범위가 r=128 창 끝에 닿음" && past2 == 0 && why128b == "",
            "BASEAREAWATCH wider: a dig job ending at the edge → r=96 at once; at 96 → 128; at 128 a warning once and nothing more");
        rec.Pins = new AreaPins(); rec.Inside.Clear(); rec.Inside.Add((0, -1, 1));
        AIBaseAreaWatch.Wider(rec, st2, false, 90, out _);
        Program.Check(st2.ReachSince == -1, "BASEAREAWATCH wider: off the edge again → the 30 minutes start over");
    }

    // ------------------------------------------------------------------ C3 검수 반영 (review-s4-c3.md)

    // the base map with a field F north of A behind A's wall (10 crops), and optionally a store room S by a door west (4 chests)
    static AreaInput Field(int moreChests = 0, bool store = false)
    {
        var a = Base();
        Fill(a, -3, 6, 3, 8, '.');
        for (int i = 0; i < 10; i++) Obj(a, "CoralRootPlant", "plant", -3 + i % 7, 6 + i / 7);
        for (int i = 0; i < moreChests; i++) Obj(a, "InventoryChest", "chest", -3 + i, 8);
        if (store) { Ring(a, -12, -3, -5, 3, 'B'); Fill(a, -11, -2, -6, 2, '.'); Obj(a, "WoodDoor", "door", -5, 0); for (int i = 0; i < 4; i++) Obj(a, "InventoryChest", "chest", -10 + i, 1); }
        return a;
    }
    static AreaRecord JudgedAs(AreaInput a, string raw, AreaPins pins = null)
    {
        var m = AIBaseAreaMap.Build(a);
        string A = m.ZoneAt(0, 0).id, B = m.ZoneAt(8, 1).id, F = m.ZoneAt(0, 7).id, S = m.ZoneAt(-8, 0)?.id ?? "-";
        var v = AIBaseAreaRules.Check(m, raw.Replace("{A}", A).Replace("{B}", B).Replace("{F}", F).Replace("{S}", S));
        var r = AIBaseAreaRules.Range(m, v.Base);
        if (pins != null) r = AIBaseAreaRules.ApplyPins(m, r, pins, null);
        var rec = AIBaseAreaRules.Record(m, r, v, "claude", "", 1);
        if (pins != null) rec.Pins = pins;
        return rec;
    }

    static void Review()
    {
        // H1: an unsure field left as it is, a store room the judge left out, a room the host dropped, a settled question's place — no b
        var unsure = JudgedAs(Field(), "{\"base\":[\"{A}\",\"{B}\"],\"unsure\":[\"{F}\"]}");
        var wU = W(unsure, Field());
        var outRec = JudgedAs(Field(store: true), "{\"base\":[\"{A}\",\"{B}\"],\"unsure\":[\"{F}\"]}");
        var wOut = W(outRec, Field(store: true));
        var ms = AIBaseAreaMap.Build(Field(store: true)); var sz = ms.ZoneAt(-8, 0);
        var dropped = JudgedAs(Field(store: true), "{\"base\":[\"{A}\",\"{B}\"],\"unsure\":[\"{F}\"]}"); dropped.Zones.RemoveAll(z => z.State == "out");
        var p = new AreaPins(); p.PinZone(sz.tiles, false, "호스트", 1); dropped.Pins = p;
        var wDrop = W(dropped, Field(store: true));
        var asked = JudgedAs(Field(store: true), "{\"base\":[\"{A}\",\"{B}\"],\"unsure\":[\"{F}\"]}"); asked.Zones.RemoveAll(z => z.State == "out");
        asked.Asks.Add(new AreaAsk { Key = "k", Why = "dropped", State = "resolved", X0 = sz.x0, Y0 = sz.y0, X1 = sz.x1, Y1 = sz.y1, N = sz.Area });
        var wAsked = W(asked, Field(store: true));
        var bare = JudgedAs(Field(store: true), "{\"base\":[\"{A}\",\"{B}\"],\"unsure\":[\"{F}\"]}"); bare.Zones.RemoveAll(z => z.State == "out");
        var wBare = W(bare, Field(store: true));
        var grown = W(unsure, Field(moreChests: 4));
        Program.Check(wU.Cases.Count == 0 && outRec.Zones.Exists(z => z.State == "out" && z.N == sz.Area) && wOut.Cases.Count == 0 && wDrop.Cases.Count == 0 && wAsked.Cases.Count == 0
                      && wBare.Cases.SequenceEqual(new[] { "b" }) && grown.Cases.SequenceEqual(new[] { "b" }) && grown.Why.Single().StartsWith("새 사람 흔적 구역"),
            $"BASEAREAWATCH 검수 H1: an unsure field as it was {S(wU)}, a store room judged out (zones state out) {S(wOut)}, dropped by the host {S(wDrop)}, its question resolved {S(wAsked)} — no b; not judged {S(wBare)}; the field with 4 chests more {S(grown)}");
        // L1: a dug tile broke into an open cave beside a record that warned of unloaded tiles — no e (only walls · doors loaded count)
        var holed = Base(); holed.Set(-5, -2, '?');
        var dig = new AreaPins(); dig.PinTiles(new List<(int y, int x0, int x1)> { (6, 0, 0), (5, 0, 0) }, "dig:d1", 1);
        var recQ = Judged(holed, dig);
        var cave = Base(); holed = null; cave.Set(-5, -2, '?'); Fill(cave, 0, 5, 0, 6, '.'); Fill(cave, -10, 7, 10, 12, '.');
        var wCave = W(recQ, cave);
        // L2: a map of another base point is not compared
        var other = AreaInput.Blank("w", 30, 0, 64); other.hasCore = true;
        var wOther = AIBaseAreaWatch.Changed(Judged(Base()), AIBaseAreaMap.Build(other));
        Program.Check(recQ.Warnings.Exists(x => x.StartsWith(AIBaseAreaRules.UnloadedWarn)) && !wCave.Cases.Contains("e") && wOther.Passed && wOther.Why.Single().StartsWith("기지 지점이 다름"),
            $"BASEAREAWATCH 검수 L1·L2·L3: open tiles next to a dug one are no old hole {S(wCave)}; another base point's map is passed over; the warning is one constant");
    }

    // nothing in the mod calls the C3 code yet (C7 wires it)
    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        var users = new List<string>();
        var names = new[] { "AIBaseAreaWatch", "WatchVerdict", "WiderState" };
        foreach (var f in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f);
            if (name == "AIBaseAreaWatch.cs") continue;
            string s = Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "");
            foreach (var t in names) if (Regex.IsMatch(s, @"\b" + t + @"\b")) users.Add(name + ":" + t);
        }
        Program.Check(users.TrueForAll(u => u.StartsWith("AIBaseArea.cs:", StringComparison.Ordinal)), $"BASEAREAWATCH wiring (C5): the watch rules are read by AIBaseArea.cs alone (ReadR; the watch itself is C7) — {string.Join(",", users)}");
    }
}
