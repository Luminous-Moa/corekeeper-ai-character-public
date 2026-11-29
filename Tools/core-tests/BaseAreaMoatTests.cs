// BaseAreaMoatTests — 기지범위 S4 해자 (사용자 결정 2026-11-15: 기지 둘레 바깥 해자는 "기지로 침"; 거리는 벽 바깥에서 "기지 벽 바깥 몇 칸(예 3칸)"):
// Core AIBaseAreaRules.Moat on made-up maps — the water outside a range within MoatReach (Chebyshev, 3) of the outer face of the
// wall round it (MoatWall layers thick at most) or of the inside where no wall stands, in 4-way pieces of MoatMin or more inside that
// band. A moat round the wall; a wall one, two and three thick (3 tiles past it in, the 4th out); a wall four thick (nothing past it);
// the range on the water with no wall (3 from the inside); a gate of doors (a door is wall); a moat cut by a bridge and the ground
// before a door; a 7-tile pool (out) and an 8-tile one (in); a big pond across the band (the band part only); water 4 tiles past the
// wall (out) and 3 (in); water inside the range (in, as before); the stand-in range the same; the host's drop kept out; the judge's
// map and prompt unchanged; base-areas.json unchanged (the moat counted again from the record and the map, not saved).
// 검수 review-s4-moat L6 (2026-11-15): lava '^' is wall (the band past a lava belt); '?' is neither wall nor face (measured from the
// inside there); a piece cut by the window's edge counts its window part only; a double wall with ground between (사용자 결정 A, as
// defined: the inner wall is the face, so the water past the outer wall is in for 1 ring or none).
using System;
using System.Collections.Generic;
using System.Linq;

public static class BaseAreaMoatTests
{
    public static void Run() { Ring(); Layers(); Thick(); Open(); Gate(); Cut(); Pools(); Pond(); Far(); Inside(); Kept(); Same(); Lava(); Unknown(); WindowEdge(); DoubleWall(); }

    static void Fill(AreaInput a, int x0, int y0, int x1, int y1, char c) { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) a.Set(x, y, c); }
    static void Frame(AreaInput a, int r, char c) { Fill(a, -r, -r, r, -r, c); Fill(a, -r, r, r, r, c); Fill(a, -r, -r, -r, r, c); Fill(a, r, -r, r, r, c); }

    // a room at the base point: made walls at ±5, the inside ±4 (81 tiles), the ground all round out to the window's edge (r=20)
    static AreaInput Room()
    {
        var a = AreaInput.Blank("t-world", 0, 0, 20, '.');
        Frame(a, 5, 'B');
        a.hasCore = true; a.coreX = 0; a.coreY = 0;
        return a;
    }
    static (AreaMap m, AreaRange r, AreaMoat moat) Judge(AreaInput a)
    {
        var m = AIBaseAreaMap.Build(a);
        var r = AIBaseAreaRules.Range(m, new[] { m.Base.id });
        return (m, r, AIBaseAreaRules.Moat(r, a));
    }
    static int Ring(int r) => (2 * r + 1) * (2 * r + 1) - (2 * r - 1) * (2 * r - 1);

    static void Ring()
    {
        var a = Room();
        Frame(a, 6, '~'); Frame(a, 7, '~');            // a moat two wide round the wall (inside + 2, + 3)
        var (m, r, moat) = Judge(a);
        int ring = Ring(6) + Ring(7);
        Program.Check(r.Inside.Count == 81 && moat.Tiles.Count == ring && moat.Pieces == 1 && moat.Small == 0 && moat.Band == ring
                      && AIBaseAreaRules.Covers(r, moat, 6, 0) && AIBaseAreaRules.Covers(r, moat, -7, -7) && AIBaseAreaRules.Covers(r, moat, 0, 7)
                      && AIBaseAreaRules.Covers(r, moat, 5, 0) && AIBaseAreaRules.Covers(r, moat, 0, 0) && !AIBaseAreaRules.Covers(r, moat, 8, 0) && !AIBaseAreaRules.Covers(r, moat, 0, -8)
                      && !r.IsInside(6, 0) && !r.IsEdge(6, 0) && moat.Tiles.All(t => a.At(t.x, t.y) == '~'),
            $"BASEAREAMOAT ring: the water round the wall is the base's ({moat.Tiles.Count}/{ring} tiles, {moat.Pieces} piece) — Covers true on it, the inside and the edge; the ground past it not; the range itself has no water");
        // the stand-in range (Fallback) takes the same rule
        var fb = BaseAreaV2Tests.OldFallback(m, out _);
        var fm = AIBaseAreaRules.Moat(fb, a);
        Program.Check(fb != null && fb.Source == "fallback" && fm.Tiles.SetEquals(moat.Tiles),
            $"BASEAREAMOAT ring: the stand-in range gets the same moat ({fm.Tiles.Count} tiles)");
    }

    // a room (the inside ±4) whose wall is k layers thick (±5 … ±(4+k)), water four rings wide past it (±(5+k) … ±(8+k)): the band is
    // measured from the wall's outer face, so 3 rings past the wall are in whatever its thickness (1…MoatWall), the 4th out. (The old
    // rule, 4 from the inside, reached 3 rings past a wall of one, 2 past two, 1 past three.)
    static AreaInput Walled(int k)
    {
        var a = AreaInput.Blank("t-world", 0, 0, 20, '.');
        for (int w = 5; w < 5 + k; w++) Frame(a, w, 'B');
        for (int w = 5 + k; w <= 8 + k; w++) Frame(a, w, '~');
        a.hasCore = true; a.coreX = 0; a.coreY = 0;
        return a;
    }
    static void Layers()
    {
        for (int k = 1; k <= AIBaseAreaRules.MoatWall; k++)
        {
            var a = Walled(k);
            var (m, r, moat) = Judge(a);
            int o = 4 + k, ring = Ring(o + 1) + Ring(o + 2) + Ring(o + 3);
            Program.Check(AIBaseAreaRules.MoatWall == 3 && AIBaseAreaRules.MoatReach == 3 && r.Inside.Count == 81 && moat.Tiles.Count == ring && moat.Band == ring && moat.Pieces == 1
                          && moat.Contains(o + 1, 0) && moat.Contains(o + 3, 0) && moat.Contains(-(o + 3), o + 3) && moat.Contains(0, -(o + 3))
                          && !moat.Contains(o + 4, 0) && !moat.Contains(o + 4, o + 4) && !AIBaseAreaRules.Covers(r, moat, o + 4, 0),
                $"BASEAREAMOAT layers: a wall {k} thick — the 3 rings of water past it are the base's ({moat.Tiles.Count}/{ring}), the 4th ring (4 past the wall) not");
        }
    }

    // a wall four thick (±5 … ±8, more than MoatWall): no outer face within reach — rock, not a wall a moat runs round; the water past
    // it (±9 … ±12) is not the base's. (Walking 3 layers and measuring from the 3rd without the face would take 2 rings past it.)
    static void Thick()
    {
        var a = Walled(4);
        var (m, r, moat) = Judge(a);
        Program.Check(r.Inside.Count == 81 && moat.Tiles.Count == 0 && moat.Band == 0 && !AIBaseAreaRules.Covers(r, moat, 9, 0) && !AIBaseAreaRules.Covers(r, moat, -9, -9),
            $"BASEAREAMOAT thick: past a wall four thick no water is the base's ({moat.Tiles.Count}, band {moat.Band})");
    }

    // the range meets the water with no wall (the east side; a range given by tiles — on a judged map the water there would be the
    // base zone's): the band is 3 from the inside there (x 5..7), x 8 out. (The old rule took x 8 too: 36 tiles.)
    static void Open()
    {
        var a = AreaInput.Blank("t-world", 0, 0, 20, '.');
        Fill(a, -5, -5, 4, -5, 'B'); Fill(a, -5, 5, 4, 5, 'B'); Fill(a, -5, -5, -5, 5, 'B');   // walls north, south, west; none east
        Fill(a, 5, -4, 9, 4, '~');                                                             // water at the inside's east side, 5 wide
        var r = new AreaRange(); for (int x = -4; x <= 4; x++) for (int y = -4; y <= 4; y++) r.Inside.Add((x, y));
        var moat = AIBaseAreaRules.Moat(r, a);
        Program.Check(moat.Tiles.Count == 27 && moat.Band == 27 && moat.Pieces == 1 && moat.Contains(5, 0) && moat.Contains(7, 4) && moat.Contains(7, -4)
                      && !moat.Contains(8, 0) && !moat.Contains(8, 4) && !moat.Contains(9, 0),
            $"BASEAREAMOAT open: where the range meets the water with no wall, 3 from the inside are the base's ({moat.Tiles.Count} = x 5..7), x 8 not");
    }

    // a gate: the east wall all doors ('D' is wall for the moat, as the range's edge takes a door): 3 past it are in (x 6..8), x 9 out.
    // (Doors not wall: the middle rows only 3 from the inside, x ≤ 7.)
    static void Gate()
    {
        var a = Room();
        Fill(a, 5, -4, 5, 4, 'D');
        Fill(a, 6, -4, 9, 4, '~');
        var (m, r, moat) = Judge(a);
        Program.Check(r.Inside.Count == 81 && r.Doors.Count == 9 && moat.Tiles.Count == 27 && moat.Contains(8, 0) && moat.Contains(8, 4) && moat.Contains(6, -4) && !moat.Contains(9, 0),
            $"BASEAREAMOAT gate: a gate of doors is the wall too — 3 past it are the base's ({moat.Tiles.Count} = x 6..8), x 9 not");
    }

    static void Cut()
    {
        var a = Room();
        Frame(a, 6, '~'); Frame(a, 7, '~');
        a.Set(5, 0, 'D'); Fill(a, 6, -1, 7, 1, '.');   // the ground before the east door (3 rows) cuts the moat
        Fill(a, -7, 0, -6, 0, '=');                     // a bridge west (laid floor)
        Fill(a, -2, 6, -2, 7, '='); Fill(a, 2, 6, 2, 7, '=');   // two bridges north: 3×2 water left between them
        var (m, r, moat) = Judge(a);
        int ring = Ring(6) + Ring(7), cut = 6 + 2 + 4;
        Program.Check(moat.Pieces == 3 && moat.Small == 6 && moat.Tiles.Count == ring - cut - 6 && moat.Band == ring - cut
                      && moat.Contains(6, 2) && moat.Contains(6, -2) && moat.Contains(-6, 1) && moat.Contains(-6, -1) && moat.Contains(3, 6) && moat.Contains(-3, 7)
                      && !moat.Contains(0, 6) && !moat.Contains(1, 7) && !moat.Contains(-1, 6) && !moat.Contains(6, 0) && !moat.Contains(-6, 0) && !moat.Contains(2, 6),
            $"BASEAREAMOAT cut: a moat cut by the ground before a door and by bridges — each piece counted alone: 3 pieces in ({moat.Tiles.Count} tiles), the 6-tile piece between two bridges out ({moat.Small}), the ground and the bridges not moat");
    }

    static void Pools()
    {
        var a = Room();
        Fill(a, -3, 7, 3, 7, '~');                      // 7 tiles north (inside + 3): a pool under MoatMin
        Fill(a, -3, -7, 4, -7, '~');                    // 8 tiles south: MoatMin
        var (m, r, moat) = Judge(a);
        Program.Check(AIBaseAreaRules.MoatMin == 8 && moat.Pieces == 1 && moat.Tiles.Count == 8 && moat.Small == 7 && !moat.Contains(0, 7) && moat.Contains(4, -7) && moat.Contains(-3, -7)
                      && !AIBaseAreaRules.Covers(r, moat, 0, 7) && AIBaseAreaRules.Covers(r, moat, 0, -7),
            $"BASEAREAMOAT pools: a 7-tile pool by the wall is not the base's (left out {moat.Small}); an 8-tile one is ({moat.Tiles.Count})");
    }

    static void Pond()
    {
        var a = Room();
        Fill(a, 7, -3, 18, 3, '~');                     // a pond east, 12×7 = 84 tiles, from inside + 3 out past the band
        var (m, r, moat) = Judge(a);
        Program.Check(moat.Pieces == 1 && moat.Tiles.Count == 14 && moat.Band == 14 && moat.Contains(7, 0) && moat.Contains(8, 3) && moat.Contains(8, -3) && !moat.Contains(9, 0) && !moat.Contains(18, 0)
                      && !AIBaseAreaRules.Covers(r, moat, 9, 0),
            $"BASEAREAMOAT pond: a big pond going on past the band — its band part only (x 7..8, {moat.Tiles.Count} of 84 tiles)");
    }

    static void Far()
    {
        var a = Room();
        Fill(a, 9, -4, 9, 4, '~');                      // 9 tiles 4 past the wall (inside + 5): out
        var (_, r, moat) = Judge(a);
        var b = Room();
        Fill(b, 8, -4, 8, 4, '~');                      // the same 3 past the wall: in
        var (_, r2, moat2) = Judge(b);
        Program.Check(AIBaseAreaRules.MoatReach == 3 && moat.Tiles.Count == 0 && moat.Band == 0 && !AIBaseAreaRules.Covers(r, moat, 9, 0)
                      && moat2.Tiles.Count == 9 && AIBaseAreaRules.Covers(r2, moat2, 8, 4) && AIBaseAreaRules.Covers(r2, moat2, 8, -4),
            $"BASEAREAMOAT far: water 4 tiles past the wall is not the base's ({moat.Tiles.Count}); 3 past it is ({moat2.Tiles.Count})");
        // diagonal: Chebyshev — (8, 8) is 3 from the wall's corner (5, 5)
        var c = Room();
        Fill(c, 8, 8, 11, 11, '~');                     // 16 tiles, only (8, 8) in the band: a piece of 1 — out
        Fill(c, -8, -8, -7, -5, '~');                   // 8 tiles off the south-west corner, all in the band — in
        var (_, r3, moat3) = Judge(c);
        Program.Check(moat3.Band == 9 && moat3.Small == 1 && moat3.Tiles.Count == 8 && moat3.Contains(-8, -8) && !moat3.Contains(8, 8),
            $"BASEAREAMOAT far: the band is Chebyshev round the wall (the corners too) — band {moat3.Band}, in {moat3.Tiles.Count}, a 1-tile corner piece out");
    }

    static void Inside()
    {
        var a = Room();
        Fill(a, -3, -3, -2, -3, '~');                   // 2 water tiles in the room (part of the base point's zone)
        Fill(a, 6, -2, 7, 2, '~');                      // and 10 by the east wall
        var (m, r, moat) = Judge(a);
        Program.Check(r.IsInside(-3, -3) && r.IsInside(-2, -3) && !moat.Contains(-3, -3) && AIBaseAreaRules.Covers(r, moat, -3, -3) && AIBaseAreaRules.Covers(r, moat, -2, -3)
                      && moat.Tiles.Count == 10 && r.Inside.Count == 81,
            "BASEAREAMOAT inside: water inside the range is in it as before (any size; not counted as moat); the moat beside it");
        // no range, no map, an empty inside: no moat (and Covers false without a range)
        var empty = new AreaRange();
        Program.Check(AIBaseAreaRules.Moat(null, a).Tiles.Count == 0 && AIBaseAreaRules.Moat(r, null).Tiles.Count == 0 && AIBaseAreaRules.Moat(empty, a).Tiles.Count == 0
                      && !AIBaseAreaRules.Covers(null, moat, 6, 0) && AIBaseAreaRules.Covers(r, null, 0, 0) && !AIBaseAreaRules.Covers(r, null, 6, 0),
            "BASEAREAMOAT inside: no range, no judged map or no inside → no moat; Covers with no moat is the range as before");
    }

    static void Kept()
    {
        var a = Room();
        Frame(a, 6, '~'); Frame(a, 7, '~');
        var (m, r, _) = Judge(a);
        // the host's drop (Dropped: a drop tile) keeps a tile out — the east side dropped
        var pins = new AreaPins();
        var drop = new List<(int x, int y)>(); for (int y = -7; y <= 7; y++) { drop.Add((6, y)); drop.Add((7, y)); }
        pins.PinZone(drop, false, "호스트", 1);
        var kept = AIBaseAreaRules.Moat(r, a, AIBaseAreaRules.Dropped(m, pins));
        Program.Check(kept.Tiles.Count == Ring(6) + Ring(7) - 30 && !kept.Contains(6, 0) && !kept.Contains(7, 7) && kept.Contains(5 + 0, 6) && kept.Contains(-6, 0),
            $"BASEAREAMOAT kept: the host's drop tiles are kept out of the moat ({kept.Tiles.Count} tiles)");
        // a dug tile outside the window still reaches into it (6.9): inside past the window's east edge, water at its edge
        var b = AreaInput.Blank("t-edge", 0, 0, 10, '.');
        Frame(b, 5, 'B'); Fill(b, 9, -4, 10, 4, '~');   // 18 tiles at the window's east edge (4 and 5 past the wall: out of the room's band)
        var mb = AIBaseAreaMap.Build(b); var rb = AIBaseAreaRules.Range(mb, new[] { mb.Base.id });
        int before = AIBaseAreaRules.Moat(rb, b).Tiles.Count;
        for (int y = -1; y <= 1; y++) rb.Inside.Add((12, y));   // dug tiles past the window (x 12: 2 past the edge at 10; 3 from x 9)
        var after = AIBaseAreaRules.Moat(rb, b);
        Program.Check(before == 0 && after.Tiles.Count == 18 && after.Contains(9, 4) && after.Contains(10, -4),
            $"BASEAREAMOAT kept: an inside tile past the window (dug, 6.9) reaches the window's water too ({before} → {after.Tiles.Count}); water past the window is unknown (none)");
    }

    // the judge's map text and prompt are the same bytes with a moat counted (the moat reads the map, writes nothing); the record and
    // base-areas.json have no moat field (counted again from the record's range and the map file each time)
    static void Same()
    {
        var a = Room();
        Frame(a, 6, '~'); Frame(a, 7, '~');
        var m = AIBaseAreaMap.Build(a);
        string text0 = AIBaseAreaMap.MapText(m), prompt0 = AIBaseAreaMap.Prompt(m), hash0 = AIBaseAreaMap.MapHash(a), input0 = AreaInput.Write(a);
        var r = AIBaseAreaRules.Range(m, new[] { m.Base.id });
        int inside0 = r.Inside.Count, edge0 = r.Edge.Count;
        var moat = AIBaseAreaRules.Moat(r, a);
        var m2 = AIBaseAreaMap.Build(a);
        Program.Check(moat.Tiles.Count > 0 && AIBaseAreaMap.MapText(m) == text0 && AIBaseAreaMap.Prompt(m) == prompt0 && AIBaseAreaMap.Prompt(m2) == prompt0
                      && AIBaseAreaMap.MapHash(a) == hash0 && AreaInput.Write(a) == input0 && r.Inside.Count == inside0 && r.Edge.Count == edge0,
            "BASEAREAMOAT same: the judge's map text, prompt, map hash and the map file are the same bytes after the moat is counted; the range is not changed");
        var rec = AIBaseAreaRules.Record(m, r, null, "", "", 1794700000);
        var set = new AIBaseAreaSet(); set.Put(rec);
        string json = set.Write();
        bool read = AIBaseAreaSet.TryRead(json, out var back);
        var again = AIBaseAreaRules.Moat(back.Bases[0].ToRange(), a);
        AreaInput.TryRead(input0, out var a2, out _);
        var fromFile = AIBaseAreaRules.Moat(back.Bases[0].ToRange(), a2);
        Program.Check(read && json.IndexOf("moat", StringComparison.OrdinalIgnoreCase) < 0 && again.Tiles.SetEquals(moat.Tiles) && fromFile.Tiles.SetEquals(moat.Tiles),
            $"BASEAREAMOAT same: base-areas.json has no moat field (as before); the record read back with its map file gives the same moat ({fromFile.Tiles.Count} tiles)");
    }
    // a range given by tiles: the inside ±k
    static AreaRange Box(int k) { var r = new AreaRange(); for (int x = -k; x <= k; x++) for (int y = -k; y <= k; y++) r.Inside.Add((x, y)); return r; }

    // L6: lava '^' is a wall tile for the moat — a lava belt two wide past the east wall (x 6..7, layers 2 and 3), water x 8..11: the
    // belt's outer face is x 7, so x 8..10 are in (27), x 11 out. (Lava open: the wall's face at x 5, only x 8 in: 9.)
    static void Lava()
    {
        var a = Room();
        Fill(a, 6, -4, 7, 4, '^');
        Fill(a, 8, -4, 11, 4, '~');
        var moat = AIBaseAreaRules.Moat(Box(4), a);
        Program.Check(moat.Tiles.Count == 27 && moat.Band == 27 && moat.Pieces == 1 && moat.Contains(8, 0) && moat.Contains(10, 4) && moat.Contains(10, -4) && !moat.Contains(11, 0),
            $"BASEAREAMOAT lava: lava is wall — 3 past a lava belt are the base's ({moat.Tiles.Count} = x 8..10), x 11 not");
    }

    // L6: '?' (not loaded) is neither wall nor open: the east wall (x 5) beside a column of '?' (x 6, y -7..7) is no face; the water
    // past it (x 7..10, y -3..3, 28) is measured from the inside (x 7 in: 7) and from the wall's corners (5, ±5), whose ground north
    // and south is open ((8, ±2), (8, ±3): 4) — 11 in one piece; x 8 |y| ≤ 1 and x 9..10 out. ('?' wall: x 7..9, 21; '?' open: x 7..8, 14.)
    static void Unknown()
    {
        var a = Room();
        Fill(a, 6, -7, 6, 7, '?');
        Fill(a, 7, -3, 10, 3, '~');
        var moat = AIBaseAreaRules.Moat(Box(4), a);
        Program.Check(moat.Tiles.Count == 11 && moat.Band == 11 && moat.Pieces == 1 && moat.Contains(7, 0) && moat.Contains(7, 3) && moat.Contains(8, 2) && moat.Contains(8, -3)
                      && !moat.Contains(8, 0) && !moat.Contains(8, 1) && !moat.Contains(9, 3) && !moat.Contains(10, 0),
            $"BASEAREAMOAT unknown: '?' is no wall and no face — the water past it is measured from the inside and the wall's open corners ({moat.Tiles.Count} of 28)");
    }

    // L6: a window of r 7 (x -7..7): water at its east edge (x 6..7) — the piece is its window part: 3 rows (6 tiles) under MoatMin out,
    // 4 rows (8) in; what lies past the window is unknown (none)
    static void WindowEdge()
    {
        var a = AreaInput.Blank("t-edge7", 0, 0, 7, '.');
        Frame(a, 5, 'B'); Fill(a, 6, -1, 7, 1, '~');
        var small = AIBaseAreaRules.Moat(Box(4), a);
        var b = AreaInput.Blank("t-edge7", 0, 0, 7, '.');
        Frame(b, 5, 'B'); Fill(b, 6, -2, 7, 1, '~');
        var big = AIBaseAreaRules.Moat(Box(4), b);
        Program.Check(small.Tiles.Count == 0 && small.Small == 6 && small.Band == 6 && big.Tiles.Count == 8 && big.Pieces == 1 && big.Contains(7, -2) && big.Contains(6, 1),
            $"BASEAREAMOAT window edge: a piece cut by the window counts its window part — 6 tiles out ({small.Small}), 8 in ({big.Tiles.Count})");
    }

    // L6 · L1 (사용자 결정 A, 2026-11-15: as defined): two walls with ground between — the inner wall (±5) touches the ground (out of the
    // range) and is the face; the outer wall (±7 or ±8) is not walked (ground between). Ground one ring wide (±6), water from ±8: ring
    // ±8 is 3 from the face — in (Ring(8) = 64), ±9 out. Ground two rings (±6, ±7), outer wall ±8, water from ±9: none.
    static void DoubleWall()
    {
        var a = Room();
        Frame(a, 7, 'B'); for (int w = 8; w <= 11; w++) Frame(a, w, '~');
        var one = AIBaseAreaRules.Moat(Box(4), a);
        var b = Room();
        Frame(b, 8, 'B'); for (int w = 9; w <= 12; w++) Frame(b, w, '~');
        var none = AIBaseAreaRules.Moat(Box(4), b);
        Program.Check(one.Tiles.Count == Ring(8) && one.Pieces == 1 && one.Contains(8, 0) && one.Contains(-8, 8) && !one.Contains(9, 0) && none.Tiles.Count == 0 && none.Band == 0,
            $"BASEAREAMOAT double wall: ground between two walls — the water past the outer wall is in for 1 ring ({one.Tiles.Count} = Ring(8)) or none ({none.Tiles.Count}) (사용자 결정 A)");
    }
}
